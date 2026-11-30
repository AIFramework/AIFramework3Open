using System;
using System.Numerics;

namespace AI.SignalProcessing;

/// <summary>Нормировка спектральной оценки (как параметр <c>scaling</c> в scipy.signal).</summary>
public enum SpectralScaling
{
    /// <summary>Спектральная плотность мощности, В²/Гц: |X|² / (fs·Σw²).</summary>
    Density,

    /// <summary>Спектр мощности, В²: |X|² / (Σw)² — синус амплитуды A даёт пик A²/2 (односторонний).</summary>
    Spectrum,
}

/// <summary>
/// Преобразование Гильберта и спектральные оценки — единственная реализация во фреймворке (определения scipy.signal:
/// <c>hilbert</c>, <c>spectrogram</c>, <c>stft</c>, <c>welch</c>).
/// </summary>
/// <remarks>
/// Окна — <see cref="WindowFunctions"/> (для спектра — периодические), ДПФ — <see cref="Fourier"/>, длина кадра любая.
/// </remarks>
public static class Spectral
{
    /// <summary>
    /// Аналитический сигнал <c>x + i·H[x]</c> честной длины n, как <c>scipy.signal.hilbert</c>: ДПФ, удвоение положительных
    /// частот, обнуление отрицательных (нулевая и найквистова — с весом 1), обратное ДПФ.
    /// </summary>
    /// <param name="x">Вещественный сигнал</param>
    public static Complex[] Analytic(ReadOnlySpan<double> x)
    {
        int n = x.Length;
        var spectrum = Fourier.ForwardReal(x);

        if (n == 0) return spectrum;

        int positive = n % 2 == 0 ? n / 2 : (n + 1) / 2;

        for (int k = 1; k < positive; k++) spectrum[k] *= 2;

        for (int k = n % 2 == 0 ? (n / 2) + 1 : positive; k < n; k++) spectrum[k] = Complex.Zero;

        return Fourier.Inverse(spectrum);
    }

    /// <summary>Преобразование Гильберта — мнимая часть <see cref="Analytic"/>.</summary>
    /// <param name="x">Вещественный сигнал</param>
    public static double[] Hilbert(ReadOnlySpan<double> x) => Array.ConvertAll(Analytic(x), c => c.Imaginary);

    /// <summary>
    /// Спектрограмма как <c>scipy.signal.spectrogram(x, fs, window, noverlap=…, detrend, scaling, mode="psd")</c>: кадры
    /// длины окна с шагом (длина − перекрытие), без продолжения сигнала; строки результата — частоты 0…fs/2, столбцы — кадры.
    /// </summary>
    /// <param name="x">Сигнал</param>
    /// <param name="sampleRate">Частота дискретизации</param>
    /// <param name="window">Окно (длина окна — длина кадра)</param>
    /// <param name="overlap">Перекрытие кадров, отсчётов (меньше длины окна)</param>
    /// <param name="detrend">Вычитать среднее кадра (scipy detrend="constant")</param>
    /// <param name="scaling">Нормировка</param>
    /// <param name="onesided">Половина спектра с удвоением (для вещественного сигнала)</param>
    public static (double[] Frequencies, double[] Times, double[,] Power) Spectrogram(ReadOnlySpan<double> x, double sampleRate,
        double[] window, int overlap, bool detrend = true, SpectralScaling scaling = SpectralScaling.Density, bool onesided = true)
    {
        ArgumentNullException.ThrowIfNull(window);
        int length = window.Length;
        CheckFrames(x.Length, length, overlap, sampleRate);

        int step = length - overlap, frames = (x.Length - overlap) / step;
        double scale = Scale(window, sampleRate, scaling);
        int bins = onesided ? (length / 2) + 1 : length;
        var power = new double[bins, frames];
        var times = new double[frames];
        var segment = new double[length];

        for (int f = 0; f < frames; f++)
        {
            Frame(x.Slice(f * step, length), window, detrend, segment);
            Complex[] spectrum = onesided ? Fourier.ForwardRealHalf(segment) : Fourier.ForwardReal(segment);

            for (int k = 0; k < bins; k++)
            {
                double p = (spectrum[k].Real * spectrum[k].Real) + (spectrum[k].Imaginary * spectrum[k].Imaginary);
                bool doubled = onesided && k > 0 && !(length % 2 == 0 && k == bins - 1);
                power[k, f] = p * scale * (doubled ? 2 : 1);
            }

            times[f] = ((f * step) + (length / 2.0)) / sampleRate;
        }

        double[] frequencies = onesided ? Fourier.HalfFrequencies(length, sampleRate) : Fourier.Frequencies(length, sampleRate);
        return (frequencies, times, power);
    }

    /// <summary>
    /// Оценка спектральной плотности методом Уэлча — среднее <see cref="Spectrogram"/> по кадрам, как
    /// <c>scipy.signal.welch(x, fs, window, noverlap=…, detrend, scaling, average="mean")</c>.
    /// </summary>
    /// <param name="x">Сигнал</param>
    /// <param name="sampleRate">Частота дискретизации</param>
    /// <param name="window">Окно (для спектра — периодическое; scipy по умолчанию — Ханн)</param>
    /// <param name="overlap">Перекрытие кадров, отсчётов (scipy по умолчанию — половина окна)</param>
    /// <param name="detrend">Вычитать среднее кадра</param>
    /// <param name="scaling">Нормировка</param>
    /// <param name="onesided">Половина спектра с удвоением</param>
    public static (double[] Frequencies, double[] Power) Welch(ReadOnlySpan<double> x, double sampleRate, double[] window, int overlap,
        bool detrend = true, SpectralScaling scaling = SpectralScaling.Density, bool onesided = true)
    {
        (double[] f, double[] t, double[,] p) = Spectrogram(x, sampleRate, window, overlap, detrend, scaling, onesided);
        var mean = new double[f.Length];

        for (int k = 0; k < f.Length; k++)
        {
            double sum = 0;

            for (int j = 0; j < t.Length; j++) sum += p[k, j];

            mean[k] = sum / t.Length;
        }

        return (f, mean);
    }

    /// <summary>
    /// Кратковременное преобразование Фурье как <c>scipy.signal.stft</c> по умолчанию (boundary="zeros", padded=True):
    /// сигнал продолжается нулями на половину окна с обеих сторон и дополняется до целого числа шагов; Z = ДПФ(кадр·w) / Σw,
    /// половина спектра; строки — частоты, столбцы — моменты времени k·шаг/fs.
    /// </summary>
    /// <param name="x">Сигнал</param>
    /// <param name="sampleRate">Частота дискретизации</param>
    /// <param name="window">Окно</param>
    /// <param name="overlap">Перекрытие кадров, отсчётов</param>
    public static (double[] Frequencies, double[] Times, Complex[,] Values) Stft(ReadOnlySpan<double> x, double sampleRate, double[] window, int overlap)
    {
        ArgumentNullException.ThrowIfNull(window);
        int length = window.Length;
        CheckFrames(Math.Max(x.Length, length), length, overlap, sampleRate);

        int step = length - overlap, half = length / 2;
        int extended = x.Length + (2 * half);
        int pad = (((-(extended - length)) % step) + step) % step % length;
        var padded = new double[extended + pad];
        x.CopyTo(padded.AsSpan(half));

        int frames = ((padded.Length - overlap) / step), bins = half + 1;
        double sum = 0;

        foreach (double w in window) sum += w;

        var values = new Complex[bins, frames];
        var times = new double[frames];
        var segment = new double[length];

        for (int f = 0; f < frames; f++)
        {
            Frame(padded.AsSpan(f * step, length), window, detrend: false, segment);
            Complex[] spectrum = Fourier.ForwardRealHalf(segment);

            for (int k = 0; k < bins; k++) values[k, f] = spectrum[k] / sum;

            times[f] = f * step / sampleRate;
        }

        return (Fourier.HalfFrequencies(length, sampleRate), times, values);
    }

    private static void Frame(ReadOnlySpan<double> source, double[] window, bool detrend, double[] target)
    {
        double mean = 0;

        if (detrend)
        {
            foreach (double v in source) mean += v;

            mean /= source.Length;
        }

        for (int i = 0; i < target.Length; i++) target[i] = (source[i] - mean) * window[i];
    }

    private static double Scale(double[] window, double sampleRate, SpectralScaling scaling)
    {
        double sum = 0, squares = 0;

        foreach (double w in window)
        {
            sum += w;
            squares += w * w;
        }

        return scaling == SpectralScaling.Density ? 1.0 / (sampleRate * squares) : 1.0 / (sum * sum);
    }

    private static void CheckFrames(int n, int length, int overlap, double sampleRate)
    {
        if (length < 1) throw new ArgumentException("Окно не может быть пустым.", nameof(length));

        if (overlap < 0 || overlap >= length)
            throw new ArgumentOutOfRangeException(nameof(overlap), $"Перекрытие {overlap} должно лежать в [0; {length}).");

        if (n < length) throw new ArgumentException($"Сигнал ({n}) короче окна ({length}).", nameof(n));

        if (!(sampleRate > 0)) throw new ArgumentOutOfRangeException(nameof(sampleRate), "Частота дискретизации должна быть положительной.");
    }
}
