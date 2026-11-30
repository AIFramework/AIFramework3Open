using AI.HighLevelFunctions;
using AI.SignalProcessing;
using System;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.DSP.DSPCore;

/// <summary>
/// Быстрые свёртка и корреляция. Адаптеры над <see cref="Convolver"/> — единственной реализацией
/// (метод — прямой или через ДПФ — выбирается там сам).
/// </summary>
[Serializable]
public static class FastConv
{
    /// <summary>
    /// Быстрая свертка (полная, длина n + m − 1)
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="ht">Импульсивный ответ</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve.")]
    public static Vector FastConvolution(Vector signal, Vector ht) => Convolver.Convolve(signal, ht);

    /// <summary>
    /// Быстрая свертка, умноженная на шаг дискретизации 1/fd
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="ht">Импульсивный ответ</param>
    /// <param name="fd">Частота дискретизации</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve и умножьте на 1/fd.")]
    public static Vector FastConvolution(Vector signal, Vector ht, double fd) => (Vector)Convolver.Convolve(signal, ht) / fd;

    /// <summary>
    /// Быстрая нормированная свертка: свёртка, делённая на произведение норм
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="ht">Импульсивный ответ</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve.")]
    public static Vector FastConvolutionNorm(Vector signal, Vector ht) =>
        (Vector)Convolver.Convolve(signal, ht) / (AnalyticGeometryFunctions.NormVect(signal) * AnalyticGeometryFunctions.NormVect(ht));

    /// <summary>
    /// Нормированная двусторонняя автокорреляция центрированного сигнала (длина 2n − 1, в центре 1)
    /// </summary>
    /// <param name="signal">Вектор сигнала</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Correlate (или Statistic.Autocorrelation для лагов ≥ 0).")]
    public static Vector FastCorrelation(Vector signal) => new Vector(FastCorrelation(signal.ToArray()));

    /// <summary>
    /// Нормированная двусторонняя автокорреляция центрированного сигнала (длина 2n − 1, в центре 1)
    /// </summary>
    /// <param name="signal">Сигнал</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Correlate (или Statistic.Autocorrelation для лагов ≥ 0).")]
    public static double[] FastCorrelation(double[] signal)
    {
        Vector centered = new Vector(signal);
        centered -= centered.Mean();
        return (Vector)Convolver.Correlate(centered, centered) / (centered * centered).Sum();
    }

    /// <summary>
    /// Нормированная взаимная корреляция центрированных сигналов, лаги −(m − 1)…n − 1 (как numpy.correlate)
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="ht">Образец</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Correlate.")]
    public static Vector FastNormCrossCorrelation(Vector signal, Vector ht)
    {
        Vector a = signal - signal.Mean(), b = ht - ht.Mean();
        return (Vector)Convolver.Correlate(a, b) / (AnalyticGeometryFunctions.NormVect(a) * AnalyticGeometryFunctions.NormVect(b));
    }

    /// <summary>
    /// Корреляция центрированных сигналов в обратном порядке лагов: элемент k — лаг m − 1 − k (Correlate(ht, signal))
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="ht">Образец</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Correlate (порядок лагов как numpy.correlate).")]
    public static Vector FastCorrelation(Vector signal, Vector ht) => Convolver.Correlate(ht - ht.Mean(), signal - signal.Mean());

    /// <summary>
    /// Секционная свертка (результат — полная свёртка, длина n + m − 1)
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="pattern">Паттерн</param>
    /// <param name="num">Число секций (не влияет на результат)</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve.")]
    public static Vector SectionalConvolutionNorm(Vector pattern, Vector signal, int num = 2) =>
        (Vector)Convolver.Convolve(signal, pattern) / (AnalyticGeometryFunctions.NormVect(signal) * AnalyticGeometryFunctions.NormVect(pattern));

    /// <summary>
    /// Секционная свертка (результат — полная свёртка, длина n + m − 1)
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="pattern">Паттерн</param>
    /// <param name="num">Число секций (не влияет на результат)</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve.")]
    public static Vector SectionalConvolution(Vector pattern, Vector signal, int num = 2) => Convolver.Convolve(signal, pattern);
}
