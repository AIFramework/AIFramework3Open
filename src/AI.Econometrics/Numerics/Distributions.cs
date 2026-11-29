using System;
using AI.Statistics;

namespace AI.Econometrics.Numerics;

/// <summary>
/// P-значения для проверки гипотез в эконометрике.
/// </summary>
/// <remarks>
/// Распределения берутся из <see cref="StatInference"/>; здесь только правила, общие для всех
/// оценок: двусторонний тест удваивает правый хвост модуля статистики, недопустимые степени
/// свободы дают <c>NaN</c>. Хвост считается напрямую, а не как <c>1 − CDF</c>: разность
/// обращается в ноль уже при p около 1e-16, и сильные эффекты становились бы неразличимы.
/// p-значения и интервалы коэффициентов здесь не считаются: их единственное правило —
/// <see cref="CoefficientEstimate.Table"/>, F по суммам квадратов — <see cref="StatInference.NestedFTest"/>.
/// </remarks>
internal static class Distributions
{
    /// <summary>Двустороннее p-значение по нормальному закону.</summary>
    public static double NormalPValue(double z) => 2.0 * StatInference.NormalSf(Math.Abs(z));

    /// <summary>Правый хвост распределения хи-квадрат.</summary>
    public static double ChiSquarePValue(double statistic, int df)
    {
        if (double.IsNaN(statistic) || df <= 0) return double.NaN;
        if (statistic <= 0) return 1.0;

        return StatInference.ChiSquaredSf(statistic, df);
    }
}
