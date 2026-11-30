using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using AI.DataStructs.Algebraic;
using AI.DataStructs.WithComplexElements;
using Complex = System.Numerics.Complex;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.SignalProcessing;

/// <summary>
/// Дискретное преобразование Фурье — единственная реализация во фреймворке (соглашения numpy.fft).
/// </summary>
/// <remarks>
/// <para>
/// Прямое: <c>X_k = Σ x_j·exp(−2πi·jk/n)</c>; обратное делит на n, как <c>numpy.fft.ifft</c>. Длина любая и
/// честная: ДПФ длины n, без молчаливого дополнения нулями до степени двойки. Длины из множителей 2, 3, 5 и
/// простых до 31 считаются смешанным основанием, остальные — алгоритмом Блюстейна; везде O(n log n).
/// Дополнение или усечение — только явным параметром длины, как <c>numpy.fft.fft(x, n)</c>.
/// </para>
/// <para>
/// План длины (поворотные множители, чирп и его спектр) строится один раз и кэшируется; рабочие буферы берутся
/// из пула. Вещественный вход чётной длины идёт отдельным путём: сигнал упаковывается в комплексный половинной
/// длины. Два вещественных сигнала считаются одним комплексным ДПФ (<see cref="ForwardRealPair"/>), пакет —
/// парами параллельно (<see cref="ForwardRealBatch"/>). Обобщённый вариант <see cref="Transform{T}"/> работает
/// одним кодом на double и float; основания 2 и 4 векторизованы.
/// </para>
/// </remarks>
public static class Fourier
{
    // ---------------------------------------------------------------- обобщённое ядро (double и float)

    /// <summary>
    /// ДПФ на месте над раздельными действительной и мнимой частями длины n (double или float).
    /// </summary>
    /// <param name="re">Действительная часть (перезаписывается)</param>
    /// <param name="im">Мнимая часть (перезаписывается)</param>
    /// <param name="inverse">Обратное преобразование (с делением на n)</param>
    public static void Transform<T>(Span<T> re, Span<T> im, bool inverse = false) where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (re.Length != im.Length)
            throw new ArgumentException("Длины действительной и мнимой частей различаются.", nameof(im));

        FftPlan<T>.Get(re.Length).Execute(re, im, inverse);
    }

    /// <summary>
    /// Двумерное ДПФ на месте: строки, затем столбцы (как <c>numpy.fft.fft2</c>); данные — построчно, rows × cols.
    /// </summary>
    /// <param name="re">Действительная часть, длина rows·cols</param>
    /// <param name="im">Мнимая часть, длина rows·cols</param>
    /// <param name="rows">Число строк</param>
    /// <param name="cols">Число столбцов</param>
    /// <param name="inverse">Обратное преобразование (с делением на rows·cols)</param>
    public static void Transform2D<T>(T[] re, T[] im, int rows, int cols, bool inverse = false) where T : unmanaged, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(re);
        ArgumentNullException.ThrowIfNull(im);

        if (rows < 0 || cols < 0 || re.Length != (long)rows * cols || im.Length != re.Length)
            throw new ArgumentException($"Ожидались массивы длины {rows}·{cols}.");

        if (rows == 0 || cols == 0) return;

        FftPlan<T> rowPlan = FftPlan<T>.Get(cols), colPlan = FftPlan<T>.Get(rows);

        Parallel.For(0, rows, r => rowPlan.Execute(re.AsSpan(r * cols, cols), im.AsSpan(r * cols, cols), inverse));

        Parallel.For(0, cols, () => ArrayPool<T>.Shared.Rent(2 * rows), (c, _, buffer) =>
        {
            Span<T> cr = buffer.AsSpan(0, rows), ci = buffer.AsSpan(rows, rows);

            for (int r = 0; r < rows; r++)
            {
                cr[r] = re[(r * cols) + c];
                ci[r] = im[(r * cols) + c];
            }

            colPlan.Execute(cr, ci, inverse);

            for (int r = 0; r < rows; r++)
            {
                re[(r * cols) + c] = cr[r];
                im[(r * cols) + c] = ci[r];
            }

            return buffer;
        }, buffer => ArrayPool<T>.Shared.Return(buffer));
    }

    // ---------------------------------------------------------------- комплексный вход (double)

    /// <summary>Прямое ДПФ комплексного сигнала, как <c>numpy.fft.fft</c>.</summary>
    /// <param name="x">Сигнал</param>
    public static Complex[] Forward(ReadOnlySpan<Complex> x) => Run(x, x.Length, inverse: false);

    /// <summary>Прямое ДПФ длины n: вход дополняется нулями или усекается, как <c>numpy.fft.fft(x, n)</c>.</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="n">Длина преобразования</param>
    public static Complex[] Forward(ReadOnlySpan<Complex> x, int n) => Run(x, n, inverse: false);

    /// <summary>Обратное ДПФ (с делением на n), как <c>numpy.fft.ifft</c>.</summary>
    /// <param name="spectrum">Спектр</param>
    public static Complex[] Inverse(ReadOnlySpan<Complex> spectrum) => Run(spectrum, spectrum.Length, inverse: true);

    /// <summary>Обратное ДПФ длины n (вход дополняется нулями или усекается), как <c>numpy.fft.ifft(X, n)</c>.</summary>
    /// <param name="spectrum">Спектр</param>
    /// <param name="n">Длина преобразования</param>
    public static Complex[] Inverse(ReadOnlySpan<Complex> spectrum, int n) => Run(spectrum, n, inverse: true);

    /// <summary>Прямое ДПФ комплексного массива, как <c>numpy.fft.fft</c>.</summary>
    /// <param name="x">Сигнал</param>
    public static Complex[] Forward(Complex[] x) => Run(x, x.Length, inverse: false);

    /// <summary>Прямое ДПФ комплексного массива длины n (дополнение нулями или усечение).</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="n">Длина преобразования</param>
    public static Complex[] Forward(Complex[] x, int n) => Run(x, n, inverse: false);

    /// <summary>Обратное ДПФ комплексного массива (с делением на n).</summary>
    /// <param name="spectrum">Спектр</param>
    public static Complex[] Inverse(Complex[] spectrum) => Run(spectrum, spectrum.Length, inverse: true);

    /// <summary>Обратное ДПФ комплексного массива длины n (дополнение нулями или усечение).</summary>
    /// <param name="spectrum">Спектр</param>
    /// <param name="n">Длина преобразования</param>
    public static Complex[] Inverse(Complex[] spectrum, int n) => Run(spectrum, n, inverse: true);

    /// <summary>Прямое ДПФ комплексного вектора.</summary>
    /// <param name="x">Сигнал</param>
    public static ComplexVector Forward(ComplexVector x) => new(Forward(Values(x)));

    /// <summary>Прямое ДПФ комплексного вектора длины n (дополнение нулями или усечение).</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="n">Длина преобразования</param>
    public static ComplexVector Forward(ComplexVector x, int n) => new(Forward(Values(x), n));

    /// <summary>Обратное ДПФ комплексного вектора (с делением на n).</summary>
    /// <param name="spectrum">Спектр</param>
    public static ComplexVector Inverse(ComplexVector spectrum) => new(Inverse(Values(spectrum)));

    /// <summary>Обратное ДПФ комплексного вектора длины n (дополнение нулями или усечение).</summary>
    /// <param name="spectrum">Спектр</param>
    /// <param name="n">Длина преобразования</param>
    public static ComplexVector Inverse(ComplexVector spectrum, int n) => new(Inverse(Values(spectrum), n));

    // ---------------------------------------------------------------- вещественный вход (double)

    /// <summary>Полный спектр (n отсчётов) вещественного сигнала, как <c>numpy.fft.fft</c>.</summary>
    /// <param name="x">Сигнал</param>
    public static Complex[] ForwardReal(ReadOnlySpan<double> x) => ForwardReal(x, x.Length);

    /// <summary>Полный спектр вещественного сигнала длины n (дополнение нулями или усечение).</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="n">Длина преобразования</param>
    public static Complex[] ForwardReal(ReadOnlySpan<double> x, int n)
    {
        Complex[] half = ForwardRealHalf(x, n);
        var full = new Complex[n];
        half.AsSpan().CopyTo(full);

        for (int k = half.Length; k < n; k++) full[k] = Complex.Conjugate(half[n - k]);

        return full;
    }

    /// <summary>Прямое ДПФ вещественного вектора (полный спектр).</summary>
    /// <param name="x">Сигнал</param>
    public static ComplexVector Forward(Vector x) => new(ForwardReal(Values(x)));

    /// <summary>Прямое ДПФ вещественного вектора длины n (дополнение нулями или усечение).</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="n">Длина преобразования</param>
    public static ComplexVector Forward(Vector x, int n) => new(ForwardReal(Values(x), n));

    /// <summary>Половина спектра вещественного сигнала, n/2 + 1 отсчётов, как <c>numpy.fft.rfft</c>.</summary>
    /// <param name="x">Сигнал</param>
    public static Complex[] ForwardRealHalf(ReadOnlySpan<double> x) => ForwardRealHalf(x, x.Length);

    /// <summary>Половина спектра вещественного сигнала длины n, как <c>numpy.fft.rfft(x, n)</c>.</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="n">Длина преобразования</param>
    public static Complex[] ForwardRealHalf(ReadOnlySpan<double> x, int n)
    {
        CheckLength(n);
        var result = new Complex[n == 0 ? 0 : (n / 2) + 1];

        if (n == 0) return result;

        int count = Math.Min(n, x.Length);

        if (n % 2 == 1 || n == 2)
        {
            double[] buffer = ArrayPool<double>.Shared.Rent(2 * n);

            try
            {
                Span<double> re = buffer.AsSpan(0, n), im = buffer.AsSpan(n, n);
                re.Clear();
                im.Clear();
                x[..count].CopyTo(re);
                FftPlan<double>.Get(n).Execute(re, im, inverse: false);

                for (int k = 0; k < result.Length; k++) result[k] = new Complex(re[k], im[k]);
            }
            finally
            {
                ArrayPool<double>.Shared.Return(buffer);
            }

            return result;
        }

        int h = n / 2;
        double[] pool = ArrayPool<double>.Shared.Rent(2 * h);

        try
        {
            Span<double> zr = pool.AsSpan(0, h), zi = pool.AsSpan(h, h);
            zr.Clear();
            zi.Clear();

            for (int j = 0; j < count; j++)
            {
                if ((j & 1) == 0) zr[j >> 1] = x[j];
                else zi[j >> 1] = x[j];
            }

            FftPlan<double>.Get(h).Execute(zr, zi, inverse: false);
            (double[] wr, double[] wi) = FftPlan<double>.Get(n).RealTwiddles();

            for (int k = 0; k <= h; k++)
            {
                int a = k % h, b = (h - k) % h;
                double er = 0.5 * (zr[a] + zr[b]), ei = 0.5 * (zi[a] - zi[b]);
                // O = −i·(Z_k − conj Z_{h−k}) / 2
                double or = 0.5 * (zi[a] + zi[b]), oi = -0.5 * (zr[a] - zr[b]);
                result[k] = new Complex(er + (wr[k] * or) - (wi[k] * oi), ei + (wr[k] * oi) + (wi[k] * or));
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(pool);
        }

        return result;
    }

    /// <summary>
    /// Вещественный сигнал длины n по половине спектра (n/2 + 1 отсчётов), как <c>numpy.fft.irfft(X, n)</c>:
    /// мнимые части нулевого отсчёта и (при чётном n) отсчёта Найквиста не учитываются.
    /// </summary>
    /// <param name="half">Половина спектра; недостающие отсчёты считаются нулями, лишние отбрасываются</param>
    /// <param name="n">Длина сигнала</param>
    public static double[] InverseRealHalf(ReadOnlySpan<Complex> half, int n)
    {
        CheckLength(n);
        var result = new double[n];

        if (n == 0) return result;

        int h = n / 2;


        if (n % 2 == 1 || n == 2)
        {
            double[] buffer = ArrayPool<double>.Shared.Rent(2 * n);

            try
            {
                Span<double> re = buffer.AsSpan(0, n), im = buffer.AsSpan(n, n);

                for (int k = 0; k <= h; k++)
                {
                    Complex v = At(half, k);
                    if (k == 0 || (n % 2 == 0 && k == h)) v = new Complex(v.Real, 0);
                    re[k] = v.Real;
                    im[k] = v.Imaginary;
                    if (k > 0 && k < n - k)
                    {
                        re[n - k] = v.Real;
                        im[n - k] = -v.Imaginary;
                    }
                }

                FftPlan<double>.Get(n).Execute(re, im, inverse: true);
                re.CopyTo(result);
            }
            finally
            {
                ArrayPool<double>.Shared.Return(buffer);
            }

            return result;
        }

        double[] pool = ArrayPool<double>.Shared.Rent(2 * h);

        try
        {
            Span<double> zr = pool.AsSpan(0, h), zi = pool.AsSpan(h, h);
            (double[] wr, double[] wi) = FftPlan<double>.Get(n).RealTwiddles();

            for (int k = 0; k < h; k++)
            {
                Complex xk = At(half, k), xc = Complex.Conjugate(At(half, h - k));
                if (k == 0)
                {
                    xk = new Complex(xk.Real, 0);
                    xc = new Complex(At(half, h).Real, 0);
                }

                Complex e = 0.5 * (xk + xc);
                Complex o = 0.5 * (xk - xc) / new Complex(wr[k], wi[k]);
                Complex z = e + (Complex.ImaginaryOne * o);
                zr[k] = z.Real;
                zi[k] = z.Imaginary;
            }

            FftPlan<double>.Get(h).Execute(zr, zi, inverse: true);

            for (int k = 0; k < h; k++)
            {
                result[2 * k] = zr[k];
                result[(2 * k) + 1] = zi[k];
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(pool);
        }

        return result;
    }

    /// <summary>
    /// Полные спектры двух вещественных сигналов одной длины одним комплексным ДПФ: z = x + iy,
    /// X_k = (Z_k + conj Z_{−k})/2, Y_k = (Z_k − conj Z_{−k})/(2i).
    /// </summary>
    /// <param name="x">Первый сигнал</param>
    /// <param name="y">Второй сигнал той же длины</param>
    public static (Complex[] First, Complex[] Second) ForwardRealPair(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        if (x.Length != y.Length)
            throw new ArgumentException($"Длины сигналов различаются: {x.Length} и {y.Length}.", nameof(y));

        int n = x.Length;
        var first = new Complex[n];
        var second = new Complex[n];

        if (n == 0) return (first, second);

        double[] pool = ArrayPool<double>.Shared.Rent(2 * n);

        try
        {
            Span<double> zr = pool.AsSpan(0, n), zi = pool.AsSpan(n, n);
            x.CopyTo(zr);
            y.CopyTo(zi);
            FftPlan<double>.Get(n).Execute(zr, zi, inverse: false);

            for (int k = 0; k < n; k++)
            {
                int c = k == 0 ? 0 : n - k;
                first[k] = new Complex(0.5 * (zr[k] + zr[c]), 0.5 * (zi[k] - zi[c]));
                second[k] = new Complex(0.5 * (zi[k] + zi[c]), -0.5 * (zr[k] - zr[c]));
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(pool);
        }

        return (first, second);
    }

    /// <summary>
    /// Полные спектры пакета вещественных сигналов: сигналы одной длины идут парами через одно комплексное ДПФ,
    /// пары считаются параллельно.
    /// </summary>
    /// <param name="signals">Сигналы</param>
    public static Complex[][] ForwardRealBatch(IReadOnlyList<double[]> signals)
    {
        ArgumentNullException.ThrowIfNull(signals);
        var result = new Complex[signals.Count][];
        var pairs = new List<(int A, int B)>();
        var pending = new Dictionary<int, int>();

        for (int i = 0; i < signals.Count; i++)
        {
            int n = (signals[i] ?? throw new ArgumentException($"Сигнал {i} равен null.", nameof(signals))).Length;

            if (pending.Remove(n, out int other)) pairs.Add((other, i));
            else pending[n] = i;
        }

        foreach (int single in pending.Values) pairs.Add((single, -1));

        Parallel.ForEach(pairs, pair =>
        {
            if (pair.B < 0)
            {
                result[pair.A] = ForwardReal(signals[pair.A]);
                return;
            }

            (result[pair.A], result[pair.B]) = ForwardRealPair(signals[pair.A], signals[pair.B]);
        });

        return result;
    }

    // ---------------------------------------------------------------- двумерное (double)

    /// <summary>Двумерное ДПФ комплексной матрицы, как <c>numpy.fft.fft2</c>.</summary>
    /// <param name="x">Матрица</param>
    public static Complex[,] Forward2D(Complex[,] x) => Run2D(x, inverse: false);

    /// <summary>Обратное двумерное ДПФ (с делением на число элементов), как <c>numpy.fft.ifft2</c>.</summary>
    /// <param name="spectrum">Спектр</param>
    public static Complex[,] Inverse2D(Complex[,] spectrum) => Run2D(spectrum, inverse: true);

    /// <summary>Двумерное ДПФ вещественной матрицы, как <c>numpy.fft.fft2</c>.</summary>
    /// <param name="x">Матрица</param>
    public static Complex[,] Forward2D(double[,] x)
    {
        ArgumentNullException.ThrowIfNull(x);
        int rows = x.GetLength(0), cols = x.GetLength(1);
        var re = new double[rows * cols];
        var im = new double[rows * cols];
        Buffer.BlockCopy(x, 0, re, 0, re.Length * sizeof(double));
        Transform2D(re, im, rows, cols);
        return ToMatrix(re, im, rows, cols);
    }

    // ---------------------------------------------------------------- частоты

    /// <summary>Частоты отсчётов ДПФ длины n, как <c>numpy.fft.fftfreq(n, 1/fs)</c>: 0, 1, …, затем отрицательные.</summary>
    /// <param name="n">Длина преобразования</param>
    /// <param name="sampleRate">Частота дискретизации</param>
    public static double[] Frequencies(int n, double sampleRate = 1.0)
    {
        CheckLength(n);
        var f = new double[n];

        for (int k = 0; k < n; k++) f[k] = (k <= (n - 1) / 2 ? k : k - n) * sampleRate / n;

        return f;
    }

    /// <summary>Частоты половины спектра, как <c>numpy.fft.rfftfreq(n, 1/fs)</c>: 0 … fs/2, n/2 + 1 отсчётов.</summary>
    /// <param name="n">Длина преобразования</param>
    /// <param name="sampleRate">Частота дискретизации</param>
    public static double[] HalfFrequencies(int n, double sampleRate = 1.0)
    {
        CheckLength(n);
        var f = new double[n == 0 ? 0 : (n / 2) + 1];

        for (int k = 0; k < f.Length; k++) f[k] = k * sampleRate / n;

        return f;
    }

    // ---------------------------------------------------------------- служебное

    private static Complex[] Run(ReadOnlySpan<Complex> x, int n, bool inverse)
    {
        CheckLength(n);
        var result = new Complex[n];

        if (n == 0) return result;

        double[] pool = ArrayPool<double>.Shared.Rent(2 * n);

        try
        {
            Span<double> re = pool.AsSpan(0, n), im = pool.AsSpan(n, n);
            re.Clear();
            im.Clear();
            int count = Math.Min(n, x.Length);

            for (int k = 0; k < count; k++)
            {
                re[k] = x[k].Real;
                im[k] = x[k].Imaginary;
            }

            FftPlan<double>.Get(n).Execute(re, im, inverse);

            for (int k = 0; k < n; k++) result[k] = new Complex(re[k], im[k]);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(pool);
        }

        return result;
    }

    private static Complex[,] Run2D(Complex[,] x, bool inverse)
    {
        ArgumentNullException.ThrowIfNull(x);
        int rows = x.GetLength(0), cols = x.GetLength(1);
        var re = new double[rows * cols];
        var im = new double[rows * cols];

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                re[(r * cols) + c] = x[r, c].Real;
                im[(r * cols) + c] = x[r, c].Imaginary;
            }
        }

        Transform2D(re, im, rows, cols, inverse);
        return ToMatrix(re, im, rows, cols);
    }

    private static Complex[,] ToMatrix(double[] re, double[] im, int rows, int cols)
    {
        var result = new Complex[rows, cols];

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++) result[r, c] = new Complex(re[(r * cols) + c], im[(r * cols) + c]);
        }

        return result;
    }

    private static ReadOnlySpan<Complex> Values(ComplexVector x) => x is null ? throw new ArgumentNullException(nameof(x)) : (Complex[])x;

    private static double[] Values(Vector x) => x is null ? throw new ArgumentNullException(nameof(x)) : x;

    private static Complex At(ReadOnlySpan<Complex> half, int k) => k < half.Length ? half[k] : Complex.Zero;

    private static void CheckLength(int n)
    {
        if (n < 0) throw new ArgumentOutOfRangeException(nameof(n), "Длина ДПФ не может быть отрицательной.");
    }
}
