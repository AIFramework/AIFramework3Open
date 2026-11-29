using System;

namespace AI.Statistics;

/// <summary>
/// Строка таблицы коэффициентов: оценка, стандартная ошибка, статистика, p-значение и 95-процентный интервал.
/// </summary>
/// <param name="Estimate">Оценка коэффициента.</param>
/// <param name="StandardError">Стандартная ошибка; NaN, если не определена.</param>
/// <param name="Statistic">Отношение оценки к ошибке (t или z).</param>
/// <param name="PValue">Двустороннее p-значение.</param>
/// <param name="Low">Нижняя граница 95-процентного интервала.</param>
/// <param name="High">Верхняя граница 95-процентного интервала.</param>
public readonly record struct CoefficientEstimate(
    double Estimate, double StandardError, double Statistic, double PValue, double Low, double High)
{
    /// <summary>
    /// Таблица коэффициентов по одному правилу (как statsmodels): при конечном числе степеней свободы — распределение
    /// Стьюдента t(df) (МНК), при <see cref="double.PositiveInfinity"/> — нормальное (модели правдоподобия, ОММ).
    /// </summary>
    /// <param name="estimates">Оценки.</param>
    /// <param name="standardErrors">Стандартные ошибки той же длины; NaN — ошибка не определена, тогда NaN и в остальных полях.</param>
    /// <param name="degreesOfFreedom">Остаточные степени свободы или <see cref="double.PositiveInfinity"/>.</param>
    /// <param name="level">Уровень доверия интервала.</param>
    public static CoefficientEstimate[] Table(
        ReadOnlySpan<double> estimates, ReadOnlySpan<double> standardErrors, double degreesOfFreedom, double level = 0.95)
    {
        if (estimates.Length != standardErrors.Length)
            throw new ArgumentException("Оценок и стандартных ошибок должно быть поровну.", nameof(standardErrors));

        bool normal = double.IsPositiveInfinity(degreesOfFreedom);
        double tail = (1 + level) / 2;
        double critical = normal ? StatInference.NormalQuantile(tail) : StatInference.TQuantile(tail, degreesOfFreedom);
        var table = new CoefficientEstimate[estimates.Length];

        for (int j = 0; j < estimates.Length; j++)
        {
            double estimate = estimates[j], error = standardErrors[j];
            double statistic = estimate / error;
            double p = double.IsNaN(statistic)
                ? double.NaN
                : 2 * (normal ? StatInference.NormalSf(Math.Abs(statistic)) : StatInference.TSf(Math.Abs(statistic), degreesOfFreedom));

            table[j] = new CoefficientEstimate(estimate, error, statistic, p, estimate - (critical * error), estimate + (critical * error));
        }

        return table;
    }
}
