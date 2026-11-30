using System;
using System.Buffers;
using System.Numerics;

namespace AI.SignalProcessing;

/// <summary>
/// Дискретное косинусное преобразование — единственная реализация во фреймворке (соглашения <c>scipy.fft.dct</c>).
/// </summary>
/// <remarks>
/// <para>
/// ДКП-II: <c>X[k] = 2·Σ x[n]·cos(πk(2n + 1)/(2N))</c> (norm = None) или ортонормированное (<c>ortho</c>:
/// X[0]·√(1/(4N)), X[k]·√(1/(2N))). ДКП-III — транспонированное ДКП-II: <c>y[k] = x[0] + 2·Σ x[n]·cos(πn(2k + 1)/(2N))</c>.
/// Обратное к ДКП-II — <see cref="Inverse"/> (как <c>scipy.fft.idct</c>, точное восстановление в обеих нормировках).
/// </para>
/// <para>
/// Счёт — одно ДПФ длины N (Makhoul, 1980): чётные отсчёты подряд, нечётные — в обратном порядке, поворот на e^{−iπk/(2N)}.
/// Длина любая, O(N log N), через <see cref="Fourier"/>.
/// </para>
/// </remarks>
public static class Dct
{
    /// <summary>ДКП-II, как <c>scipy.fft.dct(x, type=2, norm)</c>.</summary>
    /// <param name="x">Сигнал</param>
    /// <param name="orthonormal">Ортонормированное (norm="ortho") вместо norm=None</param>
    public static double[] Forward(ReadOnlySpan<double> x, bool orthonormal = false)
    {
        int n = x.Length;
        var result = new double[n];

        if (n == 0) return result;

        double[] pool = ArrayPool<double>.Shared.Rent(2 * n);

        try
        {
            Span<double> re = pool.AsSpan(0, n), im = pool.AsSpan(n, n);
            im.Clear();

            for (int j = 0; j < (n + 1) / 2; j++) re[j] = x[2 * j];

            for (int j = 0; j < n / 2; j++) re[n - 1 - j] = x[(2 * j) + 1];

            Fourier.Transform<double>(re, im);

            for (int k = 0; k < n; k++)
            {
                (double s, double c) = Math.SinCos(-Math.PI * k / (2.0 * n));
                result[k] = 2 * ((re[k] * c) - (im[k] * s));
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(pool);
        }

        if (orthonormal) Orthonormalize(result, inverse: false);

        return result;
    }

    /// <summary>Обратное к ДКП-II (= ДКП-III / 2N при norm=None), как <c>scipy.fft.idct(X, type=2, norm)</c>.</summary>
    /// <param name="spectrum">Коэффициенты ДКП-II</param>
    /// <param name="orthonormal">Ортонормированное (norm="ortho") вместо norm=None</param>
    public static double[] Inverse(ReadOnlySpan<double> spectrum, bool orthonormal = false)
    {
        int n = spectrum.Length;
        var result = new double[n];

        if (n == 0) return result;

        double[] x = spectrum.ToArray();

        if (orthonormal) Orthonormalize(x, inverse: true);

        double[] pool = ArrayPool<double>.Shared.Rent(2 * n);

        try
        {
            Span<double> re = pool.AsSpan(0, n), im = pool.AsSpan(n, n);

            // V[k] = e^{iπk/(2N)}·(X[k] − i·X[N − k]) / 2, X[N] = 0
            for (int k = 0; k < n; k++)
            {
                double a = x[k] / 2, b = k == 0 ? 0 : -x[n - k] / 2;
                (double s, double c) = Math.SinCos(Math.PI * k / (2.0 * n));
                re[k] = (a * c) - (b * s);
                im[k] = (a * s) + (b * c);
            }

            Fourier.Transform<double>(re, im, inverse: true);

            for (int j = 0; j < (n + 1) / 2; j++) result[2 * j] = re[j];

            for (int j = 0; j < n / 2; j++) result[(2 * j) + 1] = re[n - 1 - j];
        }
        finally
        {
            ArrayPool<double>.Shared.Return(pool);
        }

        return result;
    }

    /// <summary>ДКП-III без нормировки, как <c>scipy.fft.dct(x, type=3)</c>: <c>y[k] = x[0] + 2·Σ x[n]·cos(πn(2k + 1)/(2N))</c>.</summary>
    /// <param name="x">Коэффициенты</param>
    public static double[] ForwardType3(ReadOnlySpan<double> x)
    {
        double[] y = Inverse(x);

        for (int i = 0; i < y.Length; i++) y[i] *= 2.0 * x.Length;

        return y;
    }

    private static void Orthonormalize(double[] x, bool inverse)
    {
        int n = x.Length;
        double f0 = Math.Sqrt(1.0 / (4 * n)), f = Math.Sqrt(1.0 / (2 * n));

        x[0] = inverse ? x[0] / f0 : x[0] * f0;

        for (int k = 1; k < n; k++) x[k] = inverse ? x[k] / f : x[k] * f;
    }
}
