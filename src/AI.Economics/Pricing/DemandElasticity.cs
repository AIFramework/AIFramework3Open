using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.Econometrics;
using AI.Statistics;

namespace AI.Economics.Pricing;

/// <summary>
/// Оценка ценовой эластичности спроса тремя способами: наивным МНК,
/// панельной моделью с фиксированными эффектами и двухшаговым МНК.
/// </summary>
/// <remarks>
/// <para>
/// Ключевая проблема — эндогенность цены. Цену поднимают тогда, когда спрос
/// и так высок: перед праздниками, при дефиците, на растущем рынке. В данных
/// это выглядит так, будто высокая цена сама вызывает высокий спрос, и
/// наивная регрессия занижает модуль эластичности, а в тяжёлых случаях даёт
/// положительный знак — «чем дороже, тем больше покупают».
/// </para>
/// <para>
/// Два способа справиться. Панельная модель убирает всё постоянное внутри
/// товара и внутри периода, но не спасает от факторов, меняющихся вместе
/// с ценой. Инструментальные переменные решают задачу полностью, если
/// найдётся величина, влияющая на цену и не влияющая на спрос напрямую:
/// себестоимость, курс валюты, логистическая ставка.
/// </para>
/// </remarks>
public static class DemandElasticity
{
    /// <summary>Оценивает эластичность выбранным способом.</summary>
    /// <param name="observations">Наблюдения «цена — объём».</param>
    /// <param name="estimator">Способ оценки.</param>
    /// <returns>Оценка вместе с наивной для сравнения.</returns>
    /// <exception cref="ArgumentNullException">Наблюдения не заданы.</exception>
    /// <exception cref="ArgumentException">Мало наблюдений или отсутствует инструмент.</exception>
    public static ElasticityResult Estimate(
        IReadOnlyList<PriceObservation> observations,
        ElasticityEstimator estimator = ElasticityEstimator.LogLogOls)
    {
        ArgumentNullException.ThrowIfNull(observations);

        List<PriceObservation> data = [.. observations.Where(o => o.Price > 0 && o.Quantity > 0)];
        if (data.Count < 5)
            throw new ArgumentException(
                "Нужно минимум пять наблюдений с положительными ценой и объёмом.", nameof(observations));

        double naive = EstimateLogLog(data).Elasticity;

        return estimator switch
        {
            ElasticityEstimator.LogLogOls => EstimateLogLog(data) with { NaiveElasticity = naive },
            ElasticityEstimator.PanelFixedEffects => EstimatePanel(data) with { NaiveElasticity = naive },
            ElasticityEstimator.InstrumentalVariables => EstimateIv(data) with { NaiveElasticity = naive },
            _ => throw new ArgumentException("Неизвестный способ оценки.", nameof(estimator)),
        };
    }

    /// <summary>
    /// Оценивает эластичность всеми тремя способами — так видно величину
    /// смещения наивной регрессии.
    /// </summary>
    /// <param name="observations">Наблюдения «цена — объём».</param>
    /// <returns>Оценки в порядке нарастания требований к данным.</returns>
    public static IReadOnlyList<ElasticityResult> EstimateAll(IReadOnlyList<PriceObservation> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);

        var results = new List<ElasticityResult> { Estimate(observations, ElasticityEstimator.LogLogOls) };

        if (observations.Select(o => o.Unit).Distinct().Count() > 1)
            results.Add(Estimate(observations, ElasticityEstimator.PanelFixedEffects));

        if (observations.All(o => !double.IsNaN(o.Instrument)))
            results.Add(Estimate(observations, ElasticityEstimator.InstrumentalVariables));

        return results;
    }

    /// <summary>
    /// Прогноз спроса при заданной цене по модели постоянной эластичности.
    /// </summary>
    /// <param name="basePrice">Базовая цена.</param>
    /// <param name="baseQuantity">Спрос при базовой цене.</param>
    /// <param name="elasticity">Эластичность.</param>
    /// <param name="newPrice">Новая цена.</param>
    /// <returns>Ожидаемый объём продаж.</returns>
    public static double DemandAt(double basePrice, double baseQuantity, double elasticity, double newPrice)
        => basePrice > 0 && newPrice > 0
            ? baseQuantity * Math.Pow(newPrice / basePrice, elasticity)
            : 0;

    /// <summary>Кривая спроса по сетке цен — для графика и проверки формы.</summary>
    /// <param name="basePrice">Базовая цена.</param>
    /// <param name="baseQuantity">Спрос при базовой цене.</param>
    /// <param name="elasticity">Эластичность.</param>
    /// <param name="from">Начало сетки цен.</param>
    /// <param name="to">Конец сетки цен.</param>
    /// <param name="points">Число точек.</param>
    /// <returns>Цены и соответствующие объёмы.</returns>
    public static (Vector Prices, Vector Quantities) DemandCurve(
        double basePrice, double baseQuantity, double elasticity, double from, double to, int points = 60)
    {
        if (points < 2) points = 2;

        var prices = new Vector(points);
        var quantities = new Vector(points);

        for (int i = 0; i < points; i++)
        {
            double price = from + ((to - from) * i / (points - 1));
            prices[i] = price;
            quantities[i] = DemandAt(basePrice, baseQuantity, elasticity, price);
        }

        return (prices, quantities);
    }

    /// <summary>Лог-логарифмическая регрессия обычным МНК.</summary>
    private static ElasticityResult EstimateLogLog(List<PriceObservation> data)
    {
        int controls = ControlCount(data);
        int k = 2 + controls;

        var x = new Matrix(data.Count, k);
        var y = new Vector(data.Count);

        for (int i = 0; i < data.Count; i++)
        {
            x[i, 0] = 1.0;
            x[i, 1] = Math.Log(data[i].Price);
            for (int c = 0; c < controls; c++) x[i, 2 + c] = data[i].Controls![c];
            y[i] = Math.Log(data[i].Quantity);
        }

        LeastSquaresFit fit = OrdinaryLeastSquares.Fit(x, y);
        RequireFullRank(fit, "Матрица регрессоров вырождена");
        return FromFit(ElasticityEstimator.LogLogOls, fit, 1);
    }

    /// <summary>
    /// Панельная модель: двустороннее внутригрупповое преобразование убирает
    /// постоянные эффекты товара и периода.
    /// </summary>
    private static ElasticityResult EstimatePanel(List<PriceObservation> data)
    {
        int controls = ControlCount(data);
        int n = data.Count;

        var logPrice = new double[n];
        var logQuantity = new double[n];
        for (int i = 0; i < n; i++)
        {
            logPrice[i] = Math.Log(data[i].Price);
            logQuantity[i] = Math.Log(data[i].Quantity);
        }

        int[] units = [.. data.Select(o => o.Unit)];
        int[] periods = [.. data.Select(o => o.Period)];

        Demean(logPrice, units);
        Demean(logQuantity, units);

        bool hasTimeVariation = periods.Distinct().Count() > 1;
        if (hasTimeVariation)
        {
            Demean(logPrice, periods);
            Demean(logQuantity, periods);
        }

        var controlColumns = new double[controls][];
        for (int c = 0; c < controls; c++)
        {
            var column = new double[n];
            for (int i = 0; i < n; i++) column[i] = data[i].Controls![c];
            Demean(column, units);
            if (hasTimeVariation) Demean(column, periods);
            controlColumns[c] = column;
        }

        // После двустороннего преобразования свободный член тождественно нулевой.
        // R² без свободного члена у канона нецентрированный, но средний отклик после
        // вычитания групповых средних равен нулю, так что он совпадает с центрированным
        var x = new Matrix(n, 1 + controls);
        for (int i = 0; i < n; i++)
        {
            x[i, 0] = logPrice[i];
            for (int c = 0; c < controls; c++) x[i, 1 + c] = controlColumns[c][i];
        }

        LeastSquaresFit fit = OrdinaryLeastSquares.Fit(x, new Vector(logQuantity));
        RequireFullRank(fit, "Панель вырождена: цена не меняется внутри групп");

        int lostDegrees = units.Distinct().Count() + (hasTimeVariation ? periods.Distinct().Count() : 0);
        return FromFit(ElasticityEstimator.PanelFixedEffects, fit, 0) with
        {
            Observations = n - lostDegrees,
        };
    }

    /// <summary>Двухшаговый МНК с инструментом для логарифма цены.</summary>
    /// <remarks>
    /// Оценивает <see cref="InstrumentalVariables.TwoStage"/> с классической ковариацией: остатки — по
    /// фактическому логарифму цены, σ² = RSS/(n − k), ковариация σ²·(X'P_Z X)⁻¹. R² — структурный,
    /// 1 − RSS/TSS по тем же остаткам (бывает и отрицательным), а не R² второй ступени на прогнозе цены.
    /// </remarks>
    private static ElasticityResult EstimateIv(List<PriceObservation> data)
    {
        if (data.Any(o => double.IsNaN(o.Instrument) || o.Instrument <= 0))
            throw new ArgumentException(
                "Для оценки IV каждое наблюдение должно иметь положительный инструмент.", nameof(data));

        int controls = ControlCount(data);
        int n = data.Count;

        var endogenous = new Matrix(n, 1);
        var y = new Vector(n);
        Matrix? exogenous = controls > 0 ? new Matrix(n, controls) : null;
        var instruments = new Matrix(n, 1);

        for (int i = 0; i < n; i++)
        {
            endogenous[i, 0] = Math.Log(data[i].Price);
            y[i] = Math.Log(data[i].Quantity);
            for (int c = 0; c < controls; c++) exogenous![i, c] = data[i].Controls![c];
            instruments[i, 0] = Math.Log(data[i].Instrument);
        }

        // Свободный член добавляет сам двухшаговый МНК; при вырождении он отказывает с пояснением
        IvResult iv = InstrumentalVariables.TwoStage(endogenous, exogenous, instruments, y, robust: false);

        // Порядок коэффициентов: свободный член, контроли, логарифм цены
        int parameters = 2 + controls;
        Coefficient price = iv.Coefficients[parameters - 1];
        CoefficientEstimate row = CoefficientEstimate.Table([price.Estimate], [price.StandardError], n - parameters)[0];

        double mean = y.Mean(), rss = 0, tss = 0;
        for (int i = 0; i < n; i++)
        {
            rss += iv.Residuals[i] * iv.Residuals[i];
            tss += (y[i] - mean) * (y[i] - mean);
        }

        return FromRow(ElasticityEstimator.InstrumentalVariables, row, tss > 0 ? 1 - (rss / tss) : 0, n) with
        {
            FirstStageF = iv.FirstStages[0].FStatistic,
        };
    }

    /// <summary>
    /// Отказ при линейно зависимых регрессорах. Канон МНК в этом случае не отказывает, а даёт решение наименьшей
    /// нормы с предупреждением; эластичность по нему не идентифицирована, поэтому прежний отказ сохранён явно.
    /// </summary>
    private static void RequireFullRank(LeastSquaresFit fit, string reason)
    {
        if (fit.Rank < fit.Parameters)
            throw new ArgumentException($"{reason}: ранг матрицы регрессоров {fit.Rank} из {fit.Parameters}.");
    }

    // p-значение и 95-процентный интервал — по t(n − k) из таблицы канона
    private static ElasticityResult FromFit(ElasticityEstimator estimator, LeastSquaresFit fit, int index) =>
        FromRow(estimator, fit.Table[index], fit.RSquared, fit.Observations);

    private static ElasticityResult FromRow(
        ElasticityEstimator estimator, CoefficientEstimate row, double rSquared, int observations) => new()
    {
        Estimator = estimator,
        Elasticity = row.Estimate,
        StandardError = row.StandardError,
        TStatistic = row.Statistic,
        PValue = row.PValue,
        ConfidenceLow = row.Low,
        ConfidenceHigh = row.High,
        RSquared = rSquared,
        Observations = observations,
        NaiveElasticity = row.Estimate,
    };

    private static int ControlCount(List<PriceObservation> data)
    {
        int count = data[0].Controls?.Count ?? 0;
        if (count > 0 && data.Any(o => (o.Controls?.Count ?? 0) != count))
            throw new ArgumentException("Число контрольных переменных должно совпадать во всех наблюдениях.");
        return count;
    }

    /// <summary>Вычитает групповые средние — внутригрупповое преобразование.</summary>
    private static void Demean(double[] values, int[] groups)
    {
        var sums = new Dictionary<int, double>();
        var counts = new Dictionary<int, int>();

        for (int i = 0; i < values.Length; i++)
        {
            sums.TryGetValue(groups[i], out double s);
            counts.TryGetValue(groups[i], out int c);
            sums[groups[i]] = s + values[i];
            counts[groups[i]] = c + 1;
        }

        for (int i = 0; i < values.Length; i++)
            values[i] -= sums[groups[i]] / counts[groups[i]];
    }
}
