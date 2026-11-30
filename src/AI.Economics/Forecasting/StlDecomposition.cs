using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.Insights;
using AI.Econometrics;
using AI.Statistics;

namespace AI.Economics.Forecasting;

/// <summary>Результат STL-разложения ряда.</summary>
public sealed record StlResult : IInterpretable
{
    /// <summary>Исходный ряд.</summary>
    public Vector Series { get; init; } = new Vector(0);

    /// <summary>Трендовая составляющая.</summary>
    public Vector Trend { get; init; } = new Vector(0);

    /// <summary>Сезонная составляющая.</summary>
    public Vector Seasonal { get; init; } = new Vector(0);

    /// <summary>Остаток после вычитания тренда и сезонности.</summary>
    public Vector Remainder { get; init; } = new Vector(0);

    /// <summary>Ряд, очищенный от сезонности.</summary>
    public Vector SeasonallyAdjusted { get; init; } = new Vector(0);

    /// <summary>Длина сезонного цикла.</summary>
    public int Period { get; init; }

    /// <summary>
    /// Сила тренда по Хиндману: доля дисперсии, которую тренд убирает
    /// из остатка. Значения выше 0,6 означают выраженный тренд.
    /// </summary>
    public double TrendStrength { get; init; }

    /// <summary>Сила сезонности по той же шкале.</summary>
    public double SeasonalStrength { get; init; }

    /// <summary>Индексы наблюдений, признанных выбросами по остатку.</summary>
    public IReadOnlyList<int> Outliers { get; init; } = [];

    /// <inheritdoc />
    public Interpretation Interpret()
    {
        double seasonalRange = Seasonal.Count > 0 ? Seasonal.Max() - Seasonal.Min() : 0;
        double level = Series.Count > 0 ? Series.Average() : 0;
        double relativeSeasonal = Math.Abs(level) > 1e-9 ? seasonalRange / Math.Abs(level) : 0;
        double trendChange = Trend.Count > 1 ? Trend[Trend.Count - 1] - Trend[0] : 0;

        return new InterpretationBuilder("STL-разложение ряда")
            .Summary($"Сила тренда {Fmt.Num(TrendStrength)}, сила сезонности {Fmt.Num(SeasonalStrength)}. " +
                     $"Сезонный размах составляет {Fmt.Pct(relativeSeasonal)} среднего уровня ряда, " +
                     $"тренд за период наблюдений изменился на {Fmt.Num(trendChange)}.")
            .Metric("Сила тренда", TrendStrength, null,
                "выше 0,6 — тренд выражен, ниже 0,4 — его почти нет",
                TrendStrength > 0.6 ? MetricQuality.Good : MetricQuality.Neutral)
            .Metric("Сила сезонности", SeasonalStrength, null,
                "выше 0,6 — сезонность надо моделировать явно",
                SeasonalStrength > 0.6 ? MetricQuality.Good : MetricQuality.Neutral)
            .Metric("Сезонный размах", Fmt.Pct(relativeSeasonal), null,
                "относительно среднего уровня ряда")
            .Metric("Изменение тренда", trendChange, null, "от начала к концу наблюдений")
            .Metric("Выбросов", Outliers.Count, null,
                "наблюдений с остатком больше трёх межквартильных размахов",
                Outliers.Count > Series.Count * 0.05 ? MetricQuality.Warning : MetricQuality.Good, 0)
            .FindingIf(SeasonalStrength > 0.6,
                "Сезонность выражена: сравнивать месяц с предыдущим месяцем бессмысленно, " +
                "сравнивайте с тем же месяцем прошлого года или используйте очищенный ряд.")
            .FindingIf(TrendStrength > 0.6 && trendChange > 0,
                "Тренд устойчиво растущий: рост не сводится к сезонному пику.")
            .FindingIf(TrendStrength > 0.6 && trendChange < 0,
                "Тренд устойчиво снижается. Сезонные всплески маскируют это в исходном ряде.")
            .FindingIf(SeasonalStrength < 0.3,
                "Сезонность слабая: сезонная модель добавит параметров, не добавив точности.")
            .FindingIf(Outliers.Count > 0,
                $"Найдены выбросы в позициях: {string.Join(", ", Outliers.Take(10))}" +
                (Outliers.Count > 10 ? " и других" : "") +
                ". Проверьте, не промоакции ли это — их стоит вынести в отдельный регрессор.")
            .WarningIf(Series.Count < Period * 3,
                $"Ряд короче трёх сезонных циклов ({Series.Count} наблюдений при периоде {Period}). " +
                "Сезонная составляющая оценена ненадёжно.")
            .Warning("Разложение аддитивное. Если сезонный размах растёт вместе с уровнем ряда, " +
                     "прологарифмируйте ряд перед разложением.")
            .Recommendation("Используйте очищенный от сезонности ряд для отслеживания динамики " +
                            "и исходный — для планирования запасов и штата.")
            .Build();
    }
}

/// <summary>
/// STL: разложение ряда на тренд, сезонность и остаток локально взвешенной
/// регрессией.
/// </summary>
/// <remarks>
/// <para>
/// В отличие от классического разложения скользящим средним STL допускает
/// сезонность, меняющуюся во времени, и устойчив к выбросам за счёт
/// внешнего цикла с робастными весами. Это важно для реальных рядов
/// продаж, где сезонный профиль дрейфует год от года, а промоакции дают
/// разовые всплески.
/// </para>
/// <para>
/// Алгоритм: во внутреннем цикле ряд детрендируется, сезонные подряды
/// сглаживаются локальной регрессией, результат пропускается через
/// низкочастотный фильтр и вычитается, затем по очищенному ряду строится
/// тренд. Внешний цикл пересчитывает веса наблюдений по величине остатка.
/// </para>
/// </remarks>
public static class StlDecomposition
{
    /// <summary>Раскладывает ряд на составляющие (счёт — <see cref="Stl"/> в AI.Econometrics).</summary>
    /// <param name="series">Исходный ряд.</param>
    /// <param name="period">Длина сезонного цикла.</param>
    /// <param name="seasonalSpan">Окно сглаживания сезонных подрядов, нечётное.</param>
    /// <param name="trendSpan">Окно сглаживания тренда; 0 — выбрать автоматически.</param>
    /// <param name="robustIterations">Число внешних итераций устойчивости к выбросам.</param>
    /// <returns>Тренд, сезонность, остаток и их характеристики.</returns>
    /// <exception cref="ArgumentNullException">Ряд не задан.</exception>
    /// <exception cref="ArgumentException">Ряд короче двух сезонных циклов.</exception>
    public static StlResult Decompose(
        Vector series, int period, int seasonalSpan = 11, int trendSpan = 0, int robustIterations = 1)
    {
        ArgumentNullException.ThrowIfNull(series);
        StlComponents c = Stl.Decompose(series.ToArray(), period, seasonalSpan, trendSpan, robustIterations);

        return new StlResult
        {
            Series = series,
            Trend = new Vector(c.Trend),
            Seasonal = new Vector(c.Seasonal),
            Remainder = new Vector(c.Remainder),
            SeasonallyAdjusted = new Vector(c.SeasonallyAdjusted),
            Period = period,
            TrendStrength = c.TrendStrength,
            SeasonalStrength = c.SeasonalStrength,
            Outliers = c.Outliers,
        };
    }
}
