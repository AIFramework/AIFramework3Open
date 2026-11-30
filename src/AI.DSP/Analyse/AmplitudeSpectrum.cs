using System;
using System.Numerics;
using AI.SignalProcessing;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.DSP.Analyse;

/// <summary>
/// Амплитудный спектр сигнала по отсчётам времени: периодическое окно Хэмминга, половина спектра,
/// поправка на усиление окна — синус амплитуды A на частоте бина даёт пик высотой A.
/// </summary>
public static class AmplitudeSpectrum
{
    /// <summary>
    /// Частоты 0…fs/2 и амплитуды. Шаг дискретизации — (t[n−1] − t[0]) / (n − 1).
    /// </summary>
    /// <param name="time">Отсчёты времени (равномерные)</param>
    /// <param name="signal">Сигнал той же длины</param>
    public static (Vector Frequency, Vector Amplitude) Compute(Vector time, Vector signal)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(signal);

        int n = signal.Count;

        if (time.Count != n)
            throw new ArgumentException($"Длины времени ({time.Count}) и сигнала ({n}) различаются.", nameof(time));

        if (n < 2)
            throw new ArgumentException("Для спектра нужно хотя бы два отсчёта.", nameof(signal));

        double step = (time[n - 1] - time[0]) / (n - 1);

        if (!(step > 0))
            throw new ArgumentException("Время должно возрастать.", nameof(time));

        double[] window = WindowFunctions.Hamming(n, periodic: true);
        double gain = 0;
        double[] weighted = new double[n];

        for (int i = 0; i < n; i++)
        {
            weighted[i] = signal[i] * window[i];
            gain += window[i];
        }

        Complex[] half = Fourier.ForwardRealHalf(weighted);
        var amplitude = new double[half.Length];

        for (int k = 0; k < half.Length; k++)
        {
            bool edge = k == 0 || (n % 2 == 0 && k == half.Length - 1);
            amplitude[k] = half[k].Magnitude * (edge ? 1 : 2) / gain;
        }

        return (Fourier.HalfFrequencies(n, 1.0 / step), amplitude);
    }
}
