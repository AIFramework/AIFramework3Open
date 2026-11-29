using System;

namespace AI.Statistics;

public partial class Statistic
{
    /// <summary>
    /// Энтропия Шеннона распределения −Σ pᵢ·log pᵢ — единственная реализация фреймворка, как
    /// <c>scipy.stats.entropy(pk, base=...)</c>: веса нормируются к сумме 1, нулевые слагаемые дают 0.
    /// </summary>
    /// <param name="weights">Вероятности или неотрицательные веса (численности, частоты)</param>
    /// <param name="logBase">Основание логарифма: e (наты) по умолчанию, 2 — биты</param>
    /// <returns>Энтропия; пустой набор — <c>NaN</c>, как в scipy при нулевой сумме</returns>
    /// <exception cref="ArgumentOutOfRangeException">Отрицательный или не конечный вес, основание не больше 0 или равно 1.</exception>
    /// <remarks>
    /// Прежде формула была записана в AI.Biology (индекс Шеннона), AI.Psychology (информация по Хику) и во вставленном
    /// NWaves отдельно.
    /// </remarks>
    public static double Entropy(ReadOnlySpan<double> weights, double logBase = Math.E)
    {
        if (!(logBase > 0) || logBase == 1 || double.IsInfinity(logBase))
            throw new ArgumentOutOfRangeException(nameof(logBase), logBase, "Основание логарифма — положительное число, не равное 1");

        double total = 0;
        foreach (double w in weights)
        {
            if (!(w >= 0) || double.IsInfinity(w))
                throw new ArgumentOutOfRangeException(nameof(weights), w, "Веса распределения — конечные неотрицательные числа");
            total += w;
        }

        if (!(total > 0)) return double.NaN;

        double sum = 0;
        foreach (double w in weights)
        {
            if (w == 0) continue;
            double p = w / total;
            sum -= p * Math.Log(p);
        }

        return sum / Math.Log(logBase);
    }
}
