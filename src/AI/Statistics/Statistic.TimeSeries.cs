using System;

namespace AI.Statistics;

public partial class Statistic
{
    /// <summary>
    /// Выборочная автокорреляционная функция r₀…r_maxLag — единственная реализация фреймворка, как
    /// <c>statsmodels.tsa.stattools.acf(x, nlags=maxLag, adjusted=False)</c>:
    /// r_k = Σ_{t=k}^{n−1} (x_t − x̄)(x_{t−k} − x̄) / Σ (x_t − x̄)².
    /// </summary>
    /// <param name="series">Ряд</param>
    /// <param name="maxLag">Наибольший лаг (не меньше 0)</param>
    /// <returns>
    /// Массив длины maxLag + 1; лаг не меньше длины ряда — <c>NaN</c>, постоянный ряд — <c>NaN</c> во всех лагах
    /// (0/0, как в statsmodels).
    /// </returns>
    /// <remarks>
    /// Прежде АКФ была записана десять раз: ARIMA, ETS, Theta (×2), StateSpace (Льюнг — Бокс), TrajectoryAnalysis;
    /// часть копий у постоянного ряда возвращала 0, часть — NaN.
    /// </remarks>
    public static double[] Autocorrelation(ReadOnlySpan<double> series, int maxLag)
    {
        if (maxLag < 0)
            throw new ArgumentOutOfRangeException(nameof(maxLag), maxLag, "Наибольший лаг не может быть отрицательным");

        int n = series.Length;
        var result = new double[maxLag + 1];

        double denominator = SumOfSquaredDeviations(series);
        if (n == 0 || !(denominator > 0))
        {
            Array.Fill(result, double.NaN);
            return result;
        }

        var (mean, _, _) = StatUtils.MeanAndVariance(series);

        for (int lag = 0; lag <= maxLag; lag++)
        {
            if (lag >= n)
            {
                result[lag] = double.NaN;
                continue;
            }

            double sum = 0;
            for (int t = lag; t < n; t++)
                sum += (series[t] - mean) * (series[t - lag] - mean);

            result[lag] = sum / denominator;
        }

        return result;
    }

    /// <summary>Автокорреляция на одном лаге — <see cref="Autocorrelation(ReadOnlySpan{double}, int)"/>[lag].</summary>
    /// <param name="series">Ряд</param>
    /// <param name="lag">Лаг</param>
    public static double AutocorrelationAt(ReadOnlySpan<double> series, int lag)
    {
        if (lag < 0)
            throw new ArgumentOutOfRangeException(nameof(lag), lag, "Лаг не может быть отрицательным");

        int n = series.Length;
        double denominator = SumOfSquaredDeviations(series);
        if (lag >= n || !(denominator > 0)) return double.NaN;

        var (mean, _, _) = StatUtils.MeanAndVariance(series);

        double sum = 0;
        for (int t = lag; t < n; t++)
            sum += (series[t] - mean) * (series[t - lag] - mean);

        return sum / denominator;
    }

    /// <summary>
    /// Скользящее среднее с окном <paramref name="window"/> — только полные окна, как
    /// <c>pandas.Series.rolling(window).mean().dropna()</c>: длина n − window + 1.
    /// </summary>
    /// <param name="series">Ряд</param>
    /// <param name="window">Ширина окна (не меньше 1)</param>
    /// <returns>Средние полных окон; ряд короче окна — пустой массив</returns>
    /// <remarks>Прежде — AI.DSP <c>Filters.MAv</c> (не видна AI.Economics) и копия в STL.</remarks>
    public static double[] MovingAverage(ReadOnlySpan<double> series, int window)
    {
        if (window < 1)
            throw new ArgumentOutOfRangeException(nameof(window), window, "Окно скользящего среднего — не меньше одного отсчёта");

        int n = series.Length;
        if (n < window) return [];

        var result = new double[n - window + 1];

        // Сумма окна пересчитывается каждые window шагов заново: накопленная сдвигами ошибка не растёт с длиной ряда
        for (int start = 0; start < result.Length; start += window)
        {
            double sum = 0;
            for (int i = start; i < start + window; i++) sum += series[i];
            result[start] = sum / window;

            int last = Math.Min(start + window, result.Length);
            for (int i = start + 1; i < last; i++)
            {
                sum += series[i + window - 1] - series[i - 1];
                result[i] = sum / window;
            }
        }

        return result;
    }

    /// <summary>
    /// Экспоненциальное скользящее среднее y₀ = x₀, y_t = α·x_t + (1 − α)·y_{t−1}, как
    /// <c>pandas.Series.ewm(alpha=α, adjust=False).mean()</c>.
    /// </summary>
    /// <param name="series">Ряд</param>
    /// <param name="alpha">Вес нового отсчёта, (0; 1]</param>
    /// <remarks>Прежде — AI.DSP <c>Filters.ExpAv</c> и простое сглаживание в ThetaMethod.</remarks>
    public static double[] ExponentialMovingAverage(ReadOnlySpan<double> series, double alpha)
    {
        if (!(alpha > 0 && alpha <= 1))
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "Вес нового отсчёта лежит в (0; 1]");

        var result = new double[series.Length];
        if (series.Length == 0) return result;

        result[0] = series[0];
        for (int t = 1; t < series.Length; t++)
            result[t] = (alpha * series[t]) + ((1 - alpha) * result[t - 1]);

        return result;
    }
}
