using System;
using System.Collections.Generic;
using System.Linq;
using AI.Statistics;

namespace AI.Econometrics;

/// <summary>
/// Составляющие разложения STL: тренд, сезонность, остаток, сезонно скорректированный ряд, сила составляющих по
/// Хиндману и выбросы остатка.
/// </summary>
/// <param name="Trend">Тренд</param>
/// <param name="Seasonal">Сезонная составляющая</param>
/// <param name="Remainder">Остаток</param>
/// <param name="SeasonallyAdjusted">Ряд без сезонности</param>
/// <param name="TrendStrength">Сила тренда max(0, 1 − Var(R)/Var(T + R))</param>
/// <param name="SeasonalStrength">Сила сезонности max(0, 1 − Var(R)/Var(S + R))</param>
/// <param name="Outliers">Индексы остатков за пределами [Q1 − 3·IQR; Q3 + 3·IQR]</param>
public sealed record StlComponents(
    double[] Trend, double[] Seasonal, double[] Remainder, double[] SeasonallyAdjusted,
    double TrendStrength, double SeasonalStrength, IReadOnlyList<int> Outliers);

/// <summary>
/// Разложение ряда STL (Cleveland и др., 1990): сезонно-трендовое разложение локальной регрессией с внешними
/// итерациями устойчивости (бивес Тьюки) — единственная реализация во фреймворке.
/// </summary>
/// <remarks>Толкования для предметных областей — в их сборках (AI.Economics <c>StlDecomposition</c>).</remarks>
public static class Stl
{
    /// <summary>Раскладывает ряд на составляющие.</summary>
    /// <param name="series">Исходный ряд.</param>
    /// <param name="period">Длина сезонного цикла.</param>
    /// <param name="seasonalSpan">Окно сглаживания сезонных подрядов, нечётное.</param>
    /// <param name="trendSpan">Окно сглаживания тренда; 0 — выбрать автоматически.</param>
    /// <param name="robustIterations">Число внешних итераций устойчивости к выбросам.</param>
    /// <exception cref="ArgumentNullException">Ряд не задан.</exception>
    /// <exception cref="ArgumentException">Ряд короче двух сезонных циклов.</exception>
    public static StlComponents Decompose(
        double[] series, int period, int seasonalSpan = 11, int trendSpan = 0, int robustIterations = 1)
    {
        ArgumentNullException.ThrowIfNull(series);

        int n = series.Length;
        if (period < 2) throw new ArgumentException("Период должен быть не меньше двух.", nameof(period));
        if (n < 2 * period)
            throw new ArgumentException("Ряд должен покрывать минимум два сезонных цикла.", nameof(series));

        double[] y = [.. series];

        seasonalSpan = MakeOdd(Math.Max(seasonalSpan, 7));
        if (trendSpan <= 0)
            trendSpan = MakeOdd((int)Math.Ceiling(1.5 * period / (1 - (1.5 / seasonalSpan))));
        int lowPassSpan = MakeOdd(period);

        var trend = new double[n];
        var seasonal = new double[n];
        var weights = new double[n];
        for (int i = 0; i < n; i++) weights[i] = 1.0;

        for (int outer = 0; outer <= robustIterations; outer++)
        {
            for (int inner = 0; inner < 2; inner++)
            {
                var detrended = new double[n];
                for (int t = 0; t < n; t++) detrended[t] = y[t] - trend[t];

                double[] extended = SmoothCycleSubseries(detrended, weights, period, seasonalSpan, n);
                double[] lowPass = LowPassFilter(extended, period, lowPassSpan, n);

                for (int t = 0; t < n; t++) seasonal[t] = extended[t + period] - lowPass[t];

                var adjusted = new double[n];
                for (int t = 0; t < n; t++) adjusted[t] = y[t] - seasonal[t];

                trend = Loess(adjusted, weights, trendSpan);
            }

            if (outer == robustIterations) break;

            var remainder = new double[n];
            for (int t = 0; t < n; t++) remainder[t] = y[t] - trend[t] - seasonal[t];
            weights = RobustnessWeights(remainder);
        }

        var remainderFinal = new double[n];
        var adjustedFinal = new double[n];
        for (int t = 0; t < n; t++)
        {
            remainderFinal[t] = y[t] - trend[t] - seasonal[t];
            adjustedFinal[t] = y[t] - seasonal[t];
        }

        return new StlComponents(trend, seasonal, remainderFinal, adjustedFinal,
            Strength(remainderFinal, Add(remainderFinal, trend)),
            Strength(remainderFinal, Add(remainderFinal, seasonal)),
            FindOutliers(remainderFinal));
    }

    private static int MakeOdd(int value) => value % 2 == 0 ? value + 1 : value;

    private static double[] Add(double[] a, double[] b)
    {
        var result = new double[a.Length];
        for (int i = 0; i < a.Length; i++) result[i] = a[i] + b[i];
        return result;
    }

    /// <summary>
    /// Локально взвешенная регрессия: в каждой точке строится линейная
    /// аппроксимация по ближайшим соседям с трикубическими весами.
    /// </summary>
    private static double[] Loess(double[] y, double[] weights, int span)
    {
        int n = y.Length;
        var result = new double[n];
        int half = Math.Max(span / 2, 1);

        for (int t = 0; t < n; t++)
        {
            int from = Math.Max(0, t - half);
            int to = Math.Min(n - 1, t + half);
            double maxDistance = Math.Max(t - from, to - t);
            if (maxDistance <= 0) maxDistance = 1;

            double sw = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;

            for (int i = from; i <= to; i++)
            {
                double u = Math.Abs(i - t) / maxDistance;
                double tricube = u >= 1 ? 0 : Math.Pow(1 - (u * u * u), 3);
                double w = tricube * weights[i];
                if (w <= 0) continue;

                sw += w;
                sx += w * i;
                sy += w * y[i];
                sxx += w * i * i;
                sxy += w * i * y[i];
            }

            if (sw <= 0) { result[t] = y[t]; continue; }

            double denominator = (sw * sxx) - (sx * sx);
            if (Math.Abs(denominator) < 1e-12)
            {
                result[t] = sy / sw;
                continue;
            }

            double slope = ((sw * sxy) - (sx * sy)) / denominator;
            double intercept = (sy - (slope * sx)) / sw;
            result[t] = intercept + (slope * t);
        }

        return result;
    }

    /// <summary>
    /// Сглаживание сезонных подрядов с продлением на один цикл в каждую
    /// сторону — продление нужно низкочастотному фильтру следующего шага.
    /// </summary>
    private static double[] SmoothCycleSubseries(
        double[] detrended, double[] weights, int period, int span, int n)
    {
        var extended = new double[n + (2 * period)];

        for (int k = 0; k < period; k++)
        {
            int count = 0;
            for (int t = k; t < n; t += period) count++;
            if (count == 0) continue;

            var sub = new double[count];
            var subWeights = new double[count];
            int index = 0;
            for (int t = k; t < n; t += period)
            {
                sub[index] = detrended[t];
                subWeights[index] = weights[t];
                index++;
            }

            double[] smoothed = Loess(sub, subWeights, Math.Min(span, MakeOdd(Math.Max(count, 3))));

            // Значения до начала и после конца берутся продолжением
            // локальной регрессии крайних точек
            extended[k] = smoothed[0];
            for (int i = 0; i < count; i++) extended[k + period + (i * period)] = smoothed[i];

            int tail = k + period + (count * period);
            if (tail < extended.Length) extended[tail] = smoothed[count - 1];
        }

        // Позиции, не попавшие ни в один подряд, заполняются соседями
        for (int i = 1; i < extended.Length; i++)
            if (extended[i] == 0 && extended[i - 1] != 0) extended[i] = extended[i - 1];

        return extended;
    }

    /// <summary>Низкочастотный фильтр: три скользящих средних и локальная регрессия.</summary>
    private static double[] LowPassFilter(double[] extended, int period, int span, int n)
    {
        double[] first = MovingAverage(extended, period);
        double[] second = MovingAverage(first, period);
        double[] third = MovingAverage(second, 3);

        var trimmed = new double[n];
        int offset = Math.Max((third.Length - n) / 2, 0);
        for (int t = 0; t < n; t++)
        {
            int index = Math.Min(t + offset, third.Length - 1);
            trimmed[t] = third[index];
        }

        var unit = new double[n];
        for (int i = 0; i < n; i++) unit[i] = 1.0;

        return Loess(trimmed, unit, span);
    }

    // Окно в один отсчёт и ряд короче окна оставляют ряд как есть (прежнее правило STL), иначе — канон ядра
    private static double[] MovingAverage(double[] values, int window)
        => window <= 1 || values.Length < window ? values : Statistic.MovingAverage(values, window);

    /// <summary>Бивесовые веса Тьюки: выбросы получают нулевой вес.</summary>
    private static double[] RobustnessWeights(double[] remainder)
    {
        int n = remainder.Length;
        double[] absolute = [.. remainder.Select(Math.Abs).OrderBy(v => v)];
        double median = AI.Statistics.Quantile.OfSorted(absolute, 0.5);
        double scale = 6 * median;

        var weights = new double[n];
        for (int t = 0; t < n; t++)
        {
            if (scale < 1e-12) { weights[t] = 1; continue; }

            double u = Math.Abs(remainder[t]) / scale;
            weights[t] = u >= 1 ? 0 : Math.Pow(1 - (u * u), 2);
        }

        return weights;
    }

    /// <summary>
    /// Сила составляющей по Хиндману: во сколько раз она уменьшает дисперсию
    /// по сравнению с одним остатком.
    /// </summary>
    private static double Strength(double[] remainder, double[] withComponent)
    {
        double varianceRemainder = StatUtils.MeanAndVariance(remainder, skipNaN: false).variance;
        double varianceTotal = StatUtils.MeanAndVariance(withComponent, skipNaN: false).variance;
        if (varianceTotal < 1e-12) return 0;

        return Math.Max(0, 1 - (varianceRemainder / varianceTotal));
    }

    private static List<int> FindOutliers(double[] remainder)
    {
        double[] sorted = [.. remainder.OrderBy(v => v)];
        double q1 = AI.Statistics.Quantile.OfSorted(sorted, 0.25);
        double q3 = AI.Statistics.Quantile.OfSorted(sorted, 0.75);
        double iqr = q3 - q1;

        var outliers = new List<int>();
        if (iqr < 1e-12) return outliers;

        for (int t = 0; t < remainder.Length; t++)
            if (remainder[t] < q1 - (3 * iqr) || remainder[t] > q3 + (3 * iqr)) outliers.Add(t);

        return outliers;
    }
}
