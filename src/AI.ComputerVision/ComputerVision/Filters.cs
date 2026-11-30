using AI.DataStructs.Algebraic;
using AI.SignalProcessing;
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace AI.ComputerVision;

/// <summary>
/// Filters for images.
/// Свёртка и корреляция — через <see cref="Convolver"/> (режимы края scipy.ndimage).
/// </summary>
public static class ImgFilters
{
    // Порог, ниже которого не запускаем Parallel.For — иначе оверхед планировщика съест выигрыш
    private const int ParallelRowsThreshold = 64;

    /// <summary>
    /// Корреляция изображения с ядром (ядро не переворачивается), результат того же размера — как
    /// <c>scipy.ndimage.correlate</c>. Единственная реализация — <see cref="Convolver"/>.
    /// </summary>
    /// <param name="img">Изображение (матрица яркостей)</param>
    /// <param name="kernel">Ядро</param>
    /// <param name="boundary">Продолжение за край (по умолчанию отражение, как scipy)</param>
    /// <param name="constant">Значение за краем для <see cref="BoundaryMode.Constant"/></param>
    public static Matrix Correlate(Matrix img, Matrix kernel, BoundaryMode boundary = BoundaryMode.Reflect, double constant = 0) =>
        FromArray(Convolver.Correlate2D(ToArray(img), ToArray(kernel), boundary, constant));

    /// <summary>
    /// Свёртка изображения с ядром (ядро перевёрнуто), результат того же размера — как <c>scipy.ndimage.convolve</c>.
    /// </summary>
    /// <param name="img">Изображение (матрица яркостей)</param>
    /// <param name="kernel">Ядро</param>
    /// <param name="boundary">Продолжение за край (по умолчанию отражение, как scipy)</param>
    /// <param name="constant">Значение за краем для <see cref="BoundaryMode.Constant"/></param>
    public static Matrix Convolve(Matrix img, Matrix kernel, BoundaryMode boundary = BoundaryMode.Reflect, double constant = 0) =>
        FromArray(Convolver.Convolve2D(ToArray(img), ToArray(kernel), boundary, constant));

    /// <summary>
    /// Корреляция с нулями за краем (прежнее имя: это не свёртка — ядро не переворачивалось).
    /// </summary>
    [Obsolete("Это корреляция: используйте ImgFilters.Correlate (или Convolve для свёртки) с нужным режимом края.")]
    public static Matrix SpatialFilter(Matrix img, Matrix filter) => Correlate(img, filter, BoundaryMode.Constant);

    internal static double[,] ToArray(Matrix m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var a = new double[m.Height, m.Width];
        Buffer.BlockCopy(m.Data, 0, a, 0, m.Data.Length * sizeof(double));
        return a;
    }

    internal static Matrix FromArray(double[,] a)
    {
        var m = new Matrix(a.GetLength(0), a.GetLength(1));
        Buffer.BlockCopy(a, 0, m.Data, 0, m.Data.Length * sizeof(double));
        return m;
    }

    /// <summary>
    /// Медианный фильтр по окну, заданному маской (взвешенные выборки).
    /// Выход размера (H - fH + 1) × (W - fW + 1).
    /// </summary>
    public static Matrix MedianFilterMask(Matrix img, Matrix filter)
    {
        if (img is null) throw new ArgumentNullException(nameof(img));
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        int H = img.Height - filter.Height + 1;
        int W = img.Width - filter.Width + 1;
        int fH = filter.Height, fW = filter.Width;
        int iW = img.Width;
        int winSize = fH * fW;

        var newMatr = new Matrix(H, W);
        double[] src = img.Data;
        double[] dst = newMatr.Data;
        double[] flt = filter.Data;

        void Body(int i)
        {
            Span<double> buf = winSize <= 256 ? stackalloc double[winSize] : new double[winSize];
            for (int j = 0; j < W; j++)
            {
                int k = 0;
                for (int fy = 0; fy < fH; fy++)
                {
                    int row = (i + fy) * iW + j;
                    int fRow = fy * fW;
                    for (int fx = 0; fx < fW; fx++)
                        buf[k++] = src[row + fx] * flt[fRow + fx];
                }
                dst[i * W + j] = MedianInPlace(buf);
            }
        }

        if (H >= ParallelRowsThreshold)
            Parallel.For(0, H, Body);
        else
            for (int i = 0; i < H; i++) Body(i);

        return newMatr;
    }

    /// <summary>
    /// Медианный фильтр, прямоугольное окно h × w.
    /// Выход: (H - h + 1) × (W - w) — оставлено для совместимости с прежней семантикой.
    /// </summary>
    public static Matrix MedianFilter(Matrix img, int h = 3, int w = 3)
    {
        if (img is null) throw new ArgumentNullException(nameof(img));
        int H = img.Height - h + 1;
        int W = img.Width - w;                 // поведение, совпадающее со старой реализацией
        int iW = img.Width;
        int winSize = h * w;

        var newMatr = new Matrix(H, W);
        double[] src = img.Data;
        double[] dst = newMatr.Data;

        void Body(int i)
        {
            Span<double> buf = winSize <= 256 ? stackalloc double[winSize] : new double[winSize];
            for (int j = 0; j < W; j++)
            {
                int k = 0;
                for (int fy = 0; fy < h; fy++)
                {
                    int row = (i + fy) * iW + j;
                    for (int fx = 0; fx < w; fx++)
                        buf[k++] = src[row + fx];
                }
                dst[i * W + j] = MedianInPlace(buf);
            }
        }

        if (H >= ParallelRowsThreshold)
            Parallel.For(0, H, Body);
        else
            for (int i = 0; i < H; i++) Body(i);

        return newMatr;
    }

    /// <summary>
    /// Локальное СКО, результат (H - fH + 1) × (W - fW + 1).
    /// Семантика: значения предварительно взвешиваются маской (как было раньше),
    /// затем считается std по массиву взвешенных значений.
    /// </summary>
    public static Matrix StdFilter(Matrix img, Matrix filter)
    {
        if (img is null) throw new ArgumentNullException(nameof(img));
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        int H = img.Height - filter.Height + 1;
        int W = img.Width - filter.Width + 1;
        int fH = filter.Height, fW = filter.Width;
        int iW = img.Width;
        int winSize = fH * fW;

        var newMatr = new Matrix(H, W);
        double[] src = img.Data;
        double[] dst = newMatr.Data;
        double[] flt = filter.Data;

        void Body(int i)
        {
            for (int j = 0; j < W; j++)
            {
                double sum = 0.0;
                double sumSq = 0.0;
                for (int fy = 0; fy < fH; fy++)
                {
                    int row = (i + fy) * iW + j;
                    int fRow = fy * fW;
                    for (int fx = 0; fx < fW; fx++)
                    {
                        double v = src[row + fx] * flt[fRow + fx];
                        sum += v;
                        sumSq += v * v;
                    }
                }
                double mean = sum / winSize;
                double var = (sumSq / winSize) - (mean * mean);
                if (var < 0) var = 0; // численная защита
                dst[i * W + j] = Math.Sqrt(var);
            }
        }

        if (H >= ParallelRowsThreshold)
            Parallel.For(0, H, Body);
        else
            for (int i = 0; i < H; i++) Body(i);

        return newMatr;
    }

    /// <summary>
    /// Фильтрация произвольной функцией-агрегатом по окну w×h.
    /// Выход: (H - h + 1) × (W - w + 1).
    /// </summary>
    public static Matrix FunctionFilter(Matrix img, Func<Vector, double> func_filter, int w = 3, int h = 3)
    {
        if (img is null) throw new ArgumentNullException(nameof(img));
        if (func_filter is null) throw new ArgumentNullException(nameof(func_filter));

        int H = img.Height - h + 1;
        int W = img.Width - w + 1;
        int iW = img.Width;
        int winSize = w * h;

        var newMatr = new Matrix(H, W);
        double[] src = img.Data;
        double[] dst = newMatr.Data;

        // Переиспользуем Vector-обёртку на поток: один массив и один Vector per thread.
        // Vector : List<double>, используем CollectionsMarshal.AsSpan для прямой записи во внутренний буфер.
        Parallel.For(0, H,
            localInit: () => new Vector(winSize),
            body: (i, _, buf) =>
            {
                Span<double> bd = CollectionsMarshal.AsSpan(buf);
                for (int j = 0; j < W; j++)
                {
                    int k = 0;
                    for (int fy = 0; fy < h; fy++)
                    {
                        int row = (i + fy) * iW + j;
                        for (int fx = 0; fx < w; fx++)
                            bd[k++] = src[row + fx];
                    }
                    dst[i * W + j] = func_filter(buf);
                }
                return buf;
            },
            localFinally: _ => { });

        return newMatr;
    }

    /// <summary>
    /// Медиана значений Span (in-place, O(n log n) для малых n — insertion sort быстрее, чем generic Sort).
    /// </summary>
    private static double MedianInPlace(Span<double> buf)
    {
        int n = buf.Length;
        // Для типичных окон (9, 25, 49) insertion sort быстрее Quicksort и без аллокаций
        if (n <= 64)
        {
            for (int i = 1; i < n; i++)
            {
                double v = buf[i];
                int j = i - 1;
                while (j >= 0 && buf[j] > v)
                {
                    buf[j + 1] = buf[j];
                    j--;
                }
                buf[j + 1] = v;
            }
        }
        else
        {
            buf.Sort();
        }
        return buf[n / 2];
    }
}
