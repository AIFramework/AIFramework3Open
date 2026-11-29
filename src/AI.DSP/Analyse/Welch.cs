using AI.DataStructs.Algebraic;
using AI.DSP.DSPCore;
using System;
using AI.Units;

namespace AI.DSP.Analyse;

/// <summary>
/// Метода Уэлча
/// </summary>
[Serializable]
public class Welch
{
    /// <summary>
    /// Запуск метода Уэлча
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="window">Окно</param>
    /// <param name="overlap">Перекрытие</param>
    /// <param name="windowForFFT">Функция взвешивания окна</param>
    public static Vector WelchRun(Vector signal, int window, double overlap, Vector windowForFFT)
    {
        if (signal.Count < window)
            throw new ArgumentException("Signal length must be at least equal to window size", nameof(signal));

        FFT fft = new FFT(window);
        int step = Math.Max((int)((1.0 - overlap) * window), 1);

        int len = signal.Count - window;
        Vector outp = new Vector(window);
        int n = 0;

        for (int i = 0; i <= len; i += step)
        {
            n++;
            Vector data = signal.GetInterval(i, i + window);
            data *= windowForFFT;
            data = fft.CalcFFT(data).MagnitudeVector;
            outp += data * data;
        }

        if (n == 0)
            throw new InvalidOperationException("No segments were processed. Check signal length and window size.");

        outp /= n;
        return outp;
    }

    /// <summary>
    /// Запуск метода периодограммы
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="window">Окно</param>
    /// <param name="windowForFFT">Функция взвешивания окна</param>
    public static Vector BartlettRun(Vector signal, int window, Vector windowForFFT)
    {
        return WelchRun(signal, window, 0, windowForFFT);
    }


}


/// <summary>
/// Данные преобразования Уэлча
/// </summary>
[Serializable]
public class WelchData
{
    /// <summary>
    /// Спектральная плотность мощности
    /// </summary>
    public Vector PSD;

    /// <summary>
    /// Половина спектральной плотности мощности
    /// </summary>
    public Vector HalfPSD
    {
        get { return PSD.CutAndZero(PSD.Count / 2); }
    }

    /// <summary>
    /// Массив частот
    /// </summary>
    public Vector Freq;

    /// <summary>
    /// Половина массива частот
    /// </summary>
    public Vector HalfFreq
    {
        get { return Freq.CutAndZero(Freq.Count / 2); }
    }

    /// <summary>
    /// Данные преобразования Уэлча
    /// </summary>
    public WelchData(Vector spectrum, Vector freq, WelchPSDType welchPSDType = WelchPSDType.Abs)
    {

        PSD = welchPSDType == WelchPSDType.Abs ? spectrum : spectrum.Transform(x => Decibels.FromPowerRatio(x));
        Freq = freq;
    }

    /// <summary>
    /// Данные преобразования Уэлча
    /// </summary>
    public WelchData(Vector spectrum, double sr, WelchPSDType welchPSDType = WelchPSDType.Abs)
    {
        PSD = welchPSDType == WelchPSDType.Abs ? spectrum : spectrum.Transform(x => Decibels.FromPowerRatio(x));

        Freq = new Vector(PSD.Count);

        double step = sr / Freq.Count;
        Freq[0] = 0;

        for (int i = 1; i < PSD.Count; i++)
            Freq[i] = i * step;
    }
}

/// <summary>
/// Тип представления СПМ
/// </summary>
[Serializable]
public enum WelchPSDType : byte
{
    /// <summary>
    /// Децибеллы
    /// </summary>
    Db,
    /// <summary>
    /// Абсолютные значения
    /// </summary>
    Abs
}
