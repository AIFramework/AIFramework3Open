using AI.DataStructs.WithComplexElements;
using AI.HighLevelFunctions;
using AI.SignalProcessing;
using System;
using System.Numerics;
using Vector = AI.DataStructs.Algebraic.Vector;


namespace AI;

/// <summary>
/// Свёртка последовательностей. Адаптеры над <see cref="Convolver"/> — единственной реализацией.
/// </summary>
[Serializable]
public static class Convolution
{
    /// <summary>
    /// Полная линейная свертка (длина n + m − 1)
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="Ht">Импульсивный ответ</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve.")]
    public static Vector DirectConvolution(Vector signal, Vector Ht) => Convolver.Convolve(signal, Ht);

    /// <summary>
    /// Полная линейная свертка, делённая на произведение норм
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="Ht">Импульсивный ответ</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve.")]
    public static Vector ConvolutionNormal(Vector signal, Vector Ht) =>
        Convolver.Convolve(signal, Ht) / (AnalyticGeometryFunctions.NormVect(signal) * AnalyticGeometryFunctions.NormVect(Ht));

    /// <summary>
    /// Полная линейная свертка, делённая на частоту дискретизации
    /// </summary>
    /// <param name="signal">Сигнал</param>
    /// <param name="ht">Импульсивный ответ</param>
    /// <param name="fd">Частота дискретизации</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve и умножьте на 1/fd.")]
    public static Vector DirectConvolution(Vector signal, Vector ht, double fd) => Convolver.Convolve(signal, ht) / fd;

    /// <summary>
    /// Сигнал, дополненный нулями по htLen с каждой стороны
    /// </summary>
    /// <param name="st">Сигнал</param>
    /// <param name="htLen">Длинна импульсной характеристики</param>
    [Obsolete("Вспомогательная функция прежней свёртки; используйте AI.SignalProcessing.Convolver.")]
    public static Vector StWithHt(Vector st, int htLen)
    {
        double[] stN = new double[st.Count + (2 * htLen)];
        Array.Copy(st.ToArray(), 0, stN, htLen, st.Count);
        return new Vector(stN);
    }

    /// <summary>
    /// Сигнал, дополненный нулями по htLen с каждой стороны
    /// </summary>
    /// <param name="st">Сигнал</param>
    /// <param name="htLen">Длинна импульсной характеристики</param>
    [Obsolete("Вспомогательная функция прежней свёртки; используйте AI.SignalProcessing.Convolver.")]
    public static ComplexVector StWithHt(ComplexVector st, int htLen)
    {
        Complex[] stN = new Complex[st.Count + (2 * htLen)];
        Array.Copy((Complex[])st, 0, stN, htLen, st.Count);
        return new ComplexVector(stN);
    }

    /// <summary>
    /// Полная линейная свертка комплексных векторов
    /// </summary>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Convolve.")]
    public static ComplexVector DirectConvolution(ComplexVector A, ComplexVector B) =>
        new(Convolver.Convolve((Complex[])A, (Complex[])B));
}
