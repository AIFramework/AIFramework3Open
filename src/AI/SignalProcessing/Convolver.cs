using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Complex = System.Numerics.Complex;

namespace AI.SignalProcessing;

/// <summary>Длина результата одномерной свёртки и корреляции (как <c>scipy.signal.convolve</c>).</summary>
public enum ConvolutionMode
{
    /// <summary>Полная линейная свёртка, длина n + m − 1.</summary>
    Full,

    /// <summary>Центральная часть полной свёртки длины первого аргумента.</summary>
    Same,

    /// <summary>Только отсчёты без выхода за края, длина max(n, m) − min(n, m) + 1.</summary>
    Valid,
}

/// <summary>Продолжение изображения за край при двумерной фильтрации (имена и смысл scipy.ndimage).</summary>
public enum BoundaryMode
{
    /// <summary>Отражение с повтором крайнего отсчёта: d c b a | a b c d | d c b a (по умолчанию scipy.ndimage).</summary>
    Reflect,

    /// <summary>Отражение без повтора крайнего: d c b | a b c d | c b a (OpenCV BORDER_REFLECT_101).</summary>
    Mirror,

    /// <summary>Повтор крайнего отсчёта: a a a | a b c d | d d d.</summary>
    Nearest,

    /// <summary>Постоянное значение за краем (по умолчанию 0).</summary>
    Constant,

    /// <summary>Периодическое продолжение: b c d | a b c d | a b c.</summary>
    Wrap,
}

/// <summary>
/// Свёртка и корреляция — единственная реализация во фреймворке: одномерные (как <c>scipy.signal.convolve</c> /
/// <c>correlate</c>) и двумерные с режимами края (как <c>scipy.ndimage.convolve</c> / <c>correlate</c>).
/// </summary>
/// <remarks>
/// <para>
/// Свёртка переворачивает ядро: <c>y[n] = Σ h[k]·x[n − k]</c>; корреляция — нет: <c>z[k] = Σ x[l]·conj(y[l − k + m − 1])</c>
/// (лаг k − (m − 1), порядок numpy). Двумерная корреляция: <c>out[i, j] = Σ w[a, b]·in[i + a − ⌊kh/2⌋, j + b − ⌊kw/2⌋]</c>,
/// свёртка — то же с перевёрнутым ядром (центр как у scipy.ndimage).
/// </para>
/// <para>
/// Метод выбирается сам: маленькие ядра — прямой счёт (накопление строк <see cref="Vector{T}"/>), большие — через
/// <see cref="Fourier"/> с длиной из множителей 2, 3, 5. Разделимое ядро — <see cref="ConvolveSeparable"/>, два прохода.
/// </para>
/// </remarks>
public static class Convolver
{
    // Прямой счёт, пока n·m меньше порога или короткая сторона мала: ДПФ трёх длин L ≈ 6·L·log₂L операций
    private const int DirectAlways = 32;

    // ---------------------------------------------------------------- 1D, вещественные

    /// <summary>Линейная свёртка <c>y[n] = Σ h[k]·x[n − k]</c>, как <c>scipy.signal.convolve(x, h, mode)</c>.</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="h">Ядро (импульсная характеристика)</param>
    /// <param name="mode">Длина результата</param>
    public static double[] Convolve(ReadOnlySpan<double> x, ReadOnlySpan<double> h, ConvolutionMode mode = ConvolutionMode.Full)
    {
        if (x.Length == 0 || h.Length == 0) return [];

        double[] full = UseDirect(x.Length, h.Length) ? DirectFull(x, h) : FftFull(x, h);
        return Crop(full, x.Length, h.Length, mode);
    }

    /// <summary>
    /// Взаимная корреляция <c>z[k] = Σ x[l]·y[l − k + m − 1]</c> (лаги −(m − 1)…n − 1), как
    /// <c>scipy.signal.correlate(x, y, mode)</c> и <c>numpy.correlate</c>.
    /// </summary>
    /// <param name="x">Первый сигнал</param>
    /// <param name="y">Второй сигнал</param>
    /// <param name="mode">Длина результата</param>
    public static double[] Correlate(ReadOnlySpan<double> x, ReadOnlySpan<double> y, ConvolutionMode mode = ConvolutionMode.Full)
    {
        double[] reversed = y.ToArray();
        Array.Reverse(reversed);
        return Convolve(x, reversed, mode);
    }

    /// <summary>Круговая свёртка длины n = длина x (ядро сворачивается по модулю n).</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="h">Ядро (не длиннее сигнала)</param>
    public static double[] ConvolveCircular(ReadOnlySpan<double> x, ReadOnlySpan<double> h)
    {
        int n = x.Length;

        if (h.Length > n) throw new ArgumentException("Ядро круговой свёртки не длиннее сигнала.", nameof(h));

        if (n == 0) return [];

        Complex[] fx = Fourier.ForwardRealHalf(x), fh = Fourier.ForwardRealHalf(h, n);

        for (int k = 0; k < fx.Length; k++) fx[k] *= fh[k];

        return Fourier.InverseRealHalf(fx, n);
    }

    /// <summary>Линейная свёртка массивов (см. <see cref="Convolve(ReadOnlySpan{double}, ReadOnlySpan{double}, ConvolutionMode)"/>).</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="h">Ядро</param>
    /// <param name="mode">Длина результата</param>
    public static double[] Convolve(double[] x, double[] h, ConvolutionMode mode = ConvolutionMode.Full) =>
        Convolve(new ReadOnlySpan<double>(x), new ReadOnlySpan<double>(h), mode);

    /// <summary>Взаимная корреляция массивов (см. <see cref="Correlate(ReadOnlySpan{double}, ReadOnlySpan{double}, ConvolutionMode)"/>).</summary>
    /// <param name="x">Первый сигнал</param>
    /// <param name="y">Второй сигнал</param>
    /// <param name="mode">Длина результата</param>
    public static double[] Correlate(double[] x, double[] y, ConvolutionMode mode = ConvolutionMode.Full) =>
        Correlate(new ReadOnlySpan<double>(x), new ReadOnlySpan<double>(y), mode);

    /// <summary>Линейная свёртка векторов.</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="h">Ядро</param>
    /// <param name="mode">Длина результата</param>
    public static AI.DataStructs.Algebraic.Vector Convolve(AI.DataStructs.Algebraic.Vector x, AI.DataStructs.Algebraic.Vector h,
        ConvolutionMode mode = ConvolutionMode.Full) => Convolve((double[])x, (double[])h, mode);

    /// <summary>Взаимная корреляция векторов (лаги −(m − 1)…n − 1, как numpy.correlate).</summary>
    /// <param name="x">Первый сигнал</param>
    /// <param name="y">Второй сигнал</param>
    /// <param name="mode">Длина результата</param>
    public static AI.DataStructs.Algebraic.Vector Correlate(AI.DataStructs.Algebraic.Vector x, AI.DataStructs.Algebraic.Vector y,
        ConvolutionMode mode = ConvolutionMode.Full) => Correlate((double[])x, (double[])y, mode);

    // ---------------------------------------------------------------- 1D, комплексные

    /// <summary>Линейная свёртка комплексных последовательностей.</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="h">Ядро</param>
    /// <param name="mode">Длина результата</param>
    public static Complex[] Convolve(ReadOnlySpan<Complex> x, ReadOnlySpan<Complex> h, ConvolutionMode mode = ConvolutionMode.Full)
    {
        if (x.Length == 0 || h.Length == 0) return [];

        int n = x.Length + h.Length - 1;
        Complex[] full;

        if (UseDirect(x.Length, h.Length))
        {
            full = new Complex[n];

            for (int k = 0; k < h.Length; k++)
                for (int i = 0; i < x.Length; i++) full[i + k] += h[k] * x[i];
        }
        else
        {
            int l = FastLength(n);
            Complex[] fx = Fourier.Forward(x, l), fh = Fourier.Forward(h, l);

            for (int k = 0; k < l; k++) fx[k] *= fh[k];

            full = Fourier.Inverse(fx)[..n];
        }

        return Crop(full, x.Length, h.Length, mode);
    }

    /// <summary>
    /// Взаимная корреляция комплексных последовательностей с сопряжением второй: <c>z[k] = Σ x[l]·conj(y[l − k + m − 1])</c>,
    /// как <c>scipy.signal.correlate</c>.
    /// </summary>
    /// <param name="x">Первый сигнал</param>
    /// <param name="y">Второй сигнал</param>
    /// <param name="mode">Длина результата</param>
    public static Complex[] Correlate(ReadOnlySpan<Complex> x, ReadOnlySpan<Complex> y, ConvolutionMode mode = ConvolutionMode.Full)
    {
        var reversed = new Complex[y.Length];

        for (int i = 0; i < y.Length; i++) reversed[y.Length - 1 - i] = Complex.Conjugate(y[i]);

        return Convolve(x, reversed, mode);
    }

    // ---------------------------------------------------------------- 2D

    /// <summary>
    /// Двумерная корреляция с продолжением за край (как <c>scipy.ndimage.correlate</c>): результат размера изображения.
    /// </summary>
    /// <param name="image">Изображение</param>
    /// <param name="kernel">Ядро</param>
    /// <param name="boundary">Продолжение за край</param>
    /// <param name="constant">Значение за краем для <see cref="BoundaryMode.Constant"/></param>
    public static double[,] Correlate2D(double[,] image, double[,] kernel, BoundaryMode boundary = BoundaryMode.Reflect, double constant = 0) =>
        Filter2D(image, kernel, flip: false, boundary, constant);

    /// <summary>
    /// Двумерная свёртка (ядро перевёрнуто) с продолжением за край (как <c>scipy.ndimage.convolve</c>): результат
    /// размера изображения.
    /// </summary>
    /// <param name="image">Изображение</param>
    /// <param name="kernel">Ядро</param>
    /// <param name="boundary">Продолжение за край</param>
    /// <param name="constant">Значение за краем для <see cref="BoundaryMode.Constant"/></param>
    public static double[,] Convolve2D(double[,] image, double[,] kernel, BoundaryMode boundary = BoundaryMode.Reflect, double constant = 0) =>
        Filter2D(image, kernel, flip: true, boundary, constant);

    /// <summary>
    /// Свёртка с разделимым ядром <c>column ⊗ row</c> двумя одномерными проходами (сначала по строкам, затем по столбцам),
    /// каждый с продолжением за край — как последовательные <c>scipy.ndimage.convolve1d</c>.
    /// </summary>
    /// <param name="image">Изображение</param>
    /// <param name="column">Ядро по вертикали</param>
    /// <param name="row">Ядро по горизонтали</param>
    /// <param name="boundary">Продолжение за край</param>
    /// <param name="constant">Значение за краем для <see cref="BoundaryMode.Constant"/></param>
    public static double[,] ConvolveSeparable(double[,] image, ReadOnlySpan<double> column, ReadOnlySpan<double> row,
        BoundaryMode boundary = BoundaryMode.Reflect, double constant = 0)
    {
        var r = new double[1, row.Length];
        var c = new double[column.Length, 1];

        for (int i = 0; i < row.Length; i++) r[0, i] = row[i];

        for (int i = 0; i < column.Length; i++) c[i, 0] = column[i];

        return Convolve2D(Convolve2D(image, r, boundary, constant), c, boundary, constant);
    }

    /// <summary>
    /// Индекс источника для отсчёта <paramref name="i"/> за краем строки длины <paramref name="n"/>; −1 — значение-константа.
    /// </summary>
    /// <param name="i">Индекс (может быть вне 0…n − 1)</param>
    /// <param name="n">Длина</param>
    /// <param name="boundary">Продолжение за край</param>
    public static int BoundaryIndex(int i, int n, BoundaryMode boundary)
    {
        if (i >= 0 && i < n) return i;

        switch (boundary)
        {
            case BoundaryMode.Constant:
                return -1;
            case BoundaryMode.Nearest:
                return i < 0 ? 0 : n - 1;
            case BoundaryMode.Wrap:
                return ((i % n) + n) % n;
            case BoundaryMode.Mirror:
                if (n == 1) return 0;
                int p = 2 * (n - 1);
                i = ((i % p) + p) % p;
                return i < n ? i : p - i;
            default:
                int q = 2 * n;
                i = ((i % q) + q) % q;
                return i < n ? i : q - 1 - i;
        }
    }

    // ---------------------------------------------------------------- внутреннее

    private static double[,] Filter2D(double[,] image, double[,] kernel, bool flip, BoundaryMode boundary, double constant)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(kernel);
        int h = image.GetLength(0), w = image.GetLength(1), kh = kernel.GetLength(0), kw = kernel.GetLength(1);
        var result = new double[h, w];

        if (h == 0 || w == 0 || kh == 0 || kw == 0) return result;

        // Ядро корреляции: при свёртке — перевёрнутое; центр ядра свёртки как у scipy.ndimage (сдвиг для чётных размеров)
        var k = new double[kh, kw];

        for (int a = 0; a < kh; a++)
            for (int b = 0; b < kw; b++) k[a, b] = flip ? kernel[kh - 1 - a, kw - 1 - b] : kernel[a, b];

        int top = flip ? (kh - 1) / 2 : kh / 2, left = flip ? (kw - 1) / 2 : kw / 2;

        // Изображение, продолженное за край: (h + kh − 1) × (w + kw − 1)
        int ph = h + kh - 1, pw = w + kw - 1;
        var padded = new double[ph * pw];

        for (int i = 0; i < ph; i++)
        {
            int si = BoundaryIndex(i - top, h, boundary);

            for (int j = 0; j < pw; j++)
            {
                int sj = BoundaryIndex(j - left, w, boundary);
                padded[(i * pw) + j] = si < 0 || sj < 0 ? constant : image[si, sj];
            }
        }

        if (UseDirect(h * w, kh * kw))
        {
            Parallel.For(0, h, i =>
            {
                Span<double> row = new double[w];

                for (int a = 0; a < kh; a++)
                {
                    for (int b = 0; b < kw; b++)
                    {
                        double weight = k[a, b];

                        if (weight != 0) Axpy(weight, padded.AsSpan(((i + a) * pw) + b, w), row);
                    }
                }

                for (int j = 0; j < w; j++) result[i, j] = row[j];
            });

            return result;
        }

        // Большое ядро: линейная корреляция продолженного изображения через двумерное ДПФ, затем «valid»-часть
        int lh = FastLength(ph), lw = FastLength(pw);
        var re = new double[lh * lw];
        var im = new double[lh * lw];
        var kr = new double[lh * lw];
        var ki = new double[lh * lw];

        for (int i = 0; i < ph; i++) Array.Copy(padded, i * pw, re, i * lw, pw);

        // Корреляция = свёртка с перевёрнутым ядром
        for (int a = 0; a < kh; a++)
            for (int b = 0; b < kw; b++) kr[((kh - 1 - a) * lw) + (kw - 1 - b)] = k[a, b];

        Fourier.Transform2D(re, im, lh, lw);
        Fourier.Transform2D(kr, ki, lh, lw);

        for (int t = 0; t < re.Length; t++)
        {
            double r = (re[t] * kr[t]) - (im[t] * ki[t]);
            im[t] = (re[t] * ki[t]) + (im[t] * kr[t]);
            re[t] = r;
        }

        Fourier.Transform2D(re, im, lh, lw, inverse: true);

        for (int i = 0; i < h; i++)
            for (int j = 0; j < w; j++) result[i, j] = re[((i + kh - 1) * lw) + j + kw - 1];

        return result;
    }

    private static bool UseDirect(int n, int m)
    {
        long small = Math.Min(n, m), large = Math.Max(n, m);

        if (small <= DirectAlways) return true;

        double l = n + m;
        double fft = 6.0 * Math.Log2(l) * l;
        double direct = (double)small * large / Math.Max(1, Vector<double>.Count);
        return direct <= fft;
    }

    private static double[] DirectFull(ReadOnlySpan<double> x, ReadOnlySpan<double> h)
    {
        var y = new double[x.Length + h.Length - 1];

        // y[k : k + n] += h[k]·x — по одному отсчёту ядра, векторно по сигналу
        for (int k = 0; k < h.Length; k++)
            if (h[k] != 0) Axpy(h[k], x, y.AsSpan(k, x.Length));

        return y;
    }

    private static double[] FftFull(ReadOnlySpan<double> x, ReadOnlySpan<double> h)
    {
        int n = x.Length + h.Length - 1, l = FastLength(n);
        Complex[] fx = Fourier.ForwardRealHalf(x, l), fh = Fourier.ForwardRealHalf(h, l);

        for (int k = 0; k < fx.Length; k++) fx[k] *= fh[k];

        return Fourier.InverseRealHalf(fx, l)[..n];
    }

    /// <summary>y += a·x (SIMD) — общий шаг для ядра: свёртка, координатный спуск <see cref="AI.Statistics.ElasticNet"/>.</summary>
    internal static void Axpy(double a, ReadOnlySpan<double> x, Span<double> y)
    {
        int i = 0;

        if (Vector.IsHardwareAccelerated && x.Length >= Vector<double>.Count)
        {
            var va = new Vector<double>(a);
            ReadOnlySpan<Vector<double>> vx = MemoryMarshal.Cast<double, Vector<double>>(x);
            Span<Vector<double>> vy = MemoryMarshal.Cast<double, Vector<double>>(y);

            for (int j = 0; j < vx.Length; j++) vy[j] += va * vx[j];

            i = vx.Length * Vector<double>.Count;
        }

        for (; i < x.Length; i++) y[i] += a * x[i];
    }

    private static T[] Crop<T>(T[] full, int n, int m, ConvolutionMode mode) => mode switch
    {
        ConvolutionMode.Full => full,
        ConvolutionMode.Same => full[((m - 1) / 2)..(((m - 1) / 2) + n)],
        ConvolutionMode.Valid => full[(Math.Min(n, m) - 1)..Math.Max(n, m)],
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>Наименьшая длина вида 2^a·3^b·5^c не меньше n — на ней ДПФ быстрее всего.</summary>
    /// <param name="n">Нижняя граница</param>
    public static int FastLength(int n)
    {
        if (n <= 1) return 1;

        int best = int.MaxValue;

        for (long p5 = 1; p5 < best && p5 <= int.MaxValue; p5 *= 5)
        {
            for (long p35 = p5; p35 < best; p35 *= 3)
            {
                long v = p35;
                while (v < n) v *= 2;
                if (v < best) best = (int)v;
            }
        }

        return best;
    }
}
