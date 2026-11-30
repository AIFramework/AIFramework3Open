using AI.DataStructs.WithComplexElements;
using AI.SignalProcessing;
using System;
using System.Linq;
using System.Numerics;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI;

/// <summary>
/// Нормированные авто- и взаимные корреляционные функции центрированных векторов. Адаптеры над
/// <see cref="Convolver.Correlate(Vector, Vector, ConvolutionMode)"/> — единственной реализацией корреляции.
/// </summary>
[Serializable]
public static class Correlation
{
    /// <summary>
    /// ВКФ центрированных векторов, делённая на √(Σa²·Σb²); лаги −(m − 1)…n − 1 (как numpy.correlate)
    /// </summary>
    /// <param name="A">Первый вектор</param>
    /// <param name="B">Второй вектор</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Correlate.")]
    public static Vector CrossCorrelation(Vector A, Vector B)
    {
        Vector a = A - A.Mean(), b = B - B.Mean();
        double denominator = Math.Sqrt((a * a).Sum() * (b * b).Sum());

        // Постоянный вектор: корреляция не определена — нулевой вектор, как и прежде
        return denominator < double.Epsilon ? new Vector(a.Count + b.Count - 1) : Convolver.Correlate(a, b) / denominator;
    }

    /// <summary>
    /// ВКФ центрированных комплексных векторов с сопряжением второго, делённая на √(Σ|a|²·Σ|b|²)
    /// </summary>
    /// <param name="A">Первый вектор</param>
    /// <param name="B">Второй вектор</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Correlate.")]
    public static ComplexVector CrossCorrelation(ComplexVector A, ComplexVector B)
    {
        Complex[] a = A - A.Mean(), b = B - B.Mean();
        double denominator = Math.Sqrt(a.Sum(v => v.Magnitude * v.Magnitude) * b.Sum(v => v.Magnitude * v.Magnitude));

        return denominator < double.Epsilon
            ? new ComplexVector(a.Length + b.Length - 1)
            : new ComplexVector(Convolver.Correlate(a, b)) / denominator;
    }

    /// <summary>
    /// Нормированная автокорреляция действительного вектора (длина 2n − 1, в центре 1)
    /// </summary>
    /// <param name="A">Вектор</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Correlate или Statistic.Autocorrelation.")]
    public static Vector AutoCorrelation(Vector A) => CrossCorrelation(A, A);

    /// <summary>
    /// Нормированная автокорреляция комплексного вектора (длина 2n − 1, в центре 1)
    /// </summary>
    /// <param name="A">Вектор</param>
    [Obsolete("Используйте AI.SignalProcessing.Convolver.Correlate.")]
    public static ComplexVector AutoCorrelation(ComplexVector A) => CrossCorrelation(A, A);
}
