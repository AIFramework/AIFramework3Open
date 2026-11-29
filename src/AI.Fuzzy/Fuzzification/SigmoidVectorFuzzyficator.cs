using AI.DataStructs.Algebraic;
using System;
using AI.Statistics;

namespace AI.Fuzzy.Fuzzification;

/// <summary>
/// Векторный фаззификатор на базе сигмоиды
/// </summary>
[Serializable]
public class SigmoidVectorFuzzyficator : IFuzzyficatorVector
{
    private readonly double _beta = 1;

    /// <summary>
    /// Векторный фаззификатор на базе сигмоиды
    /// </summary>
    /// <param name="beta">Наклон</param>
    public SigmoidVectorFuzzyficator(double beta = 1)
    {
        _beta = beta;
    }

    /// <summary>
    /// Дефаззификация
    /// </summary>
    /// <param name="valueF">Нечеткое значение</param>
    public Vector DeFuzzyfication(Vector valueF)
    {
        return valueF.Transform(sigmoid_minus_one);
    }


    /// <summary>
    /// Фаззификация
    /// </summary>
    /// <param name="value">Значение</param>
    public Vector Fuzzyfication(Vector value)
    {
        // Логистическая функция ядра (StatUtils.Logistic), как и ActivationFunctions.Sigmoid в AI.ML
        return value.Transform(x => StatUtils.Logistic(_beta * x));
    }

    private double sigmoid_minus_one(double v)
    {
        if (v == 0) return double.MinValue;
        if (v == 1) return double.MaxValue;
        return -Math.Log((1.0 / v) - 1) / _beta;
    }
}
