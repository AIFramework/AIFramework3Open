using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.Insights;
using AI.Statistics;

namespace AI.Econometrics;

/// <summary>Способ оценки ковариационной матрицы коэффициентов.</summary>
public enum RobustVariance
{
    /// <summary>Классическая: предполагается гомоскедастичность и независимость ошибок.</summary>
    Classical,

    /// <summary>Уайт без поправки на степени свободы.</summary>
    Hc0,

    /// <summary>Уайт с поправкой <c>n/(n-k)</c>.</summary>
    Hc1,

    /// <summary>Уайт с поправкой на рычаг наблюдения.</summary>
    Hc2,

    /// <summary>Уайт с квадратом поправки на рычаг: самая консервативная версия.</summary>
    Hc3,

    /// <summary>Ньюи — Уэст: устойчивость к гетероскедастичности и автокорреляции.</summary>
    NeweyWest,

    /// <summary>Кластерные ошибки: корреляция внутри групп произвольна.</summary>
    Clustered,
}

/// <summary>Настройки оценивания линейной регрессии.</summary>
public sealed record RegressionOptions
{
    /// <summary>Способ оценки ковариационной матрицы.</summary>
    public RobustVariance Variance { get; init; } = RobustVariance.Classical;

    /// <summary>Число лагов для оценки Ньюи — Уэста; при нуле берётся правило Бартлетта.</summary>
    public int Lags { get; init; }

    /// <summary>Идентификаторы кластеров по наблюдениям для кластерных ошибок.</summary>
    public IReadOnlyList<int>? Clusters { get; init; }

    /// <summary>Веса наблюдений для взвешенного МНК; при <c>null</c> все веса равны единице.</summary>
    public IReadOnlyList<double>? Weights { get; init; }

    /// <summary>
    /// Коэффициент гребневой регуляризации: штраф на все коэффициенты, кроме свободного члена.
    /// По умолчанию 0 — обычный МНК; вырожденная матрица регрессоров тогда даёт решение наименьшей нормы
    /// и предупреждение в <see cref="RegressionResult.Warnings"/>, а не тихий сдвиг.
    /// </summary>
    public double Ridge { get; init; }

    /// <summary>Добавлять ли свободный член автоматически.</summary>
    public bool AddIntercept { get; init; } = true;

    /// <summary>Параметры, поглощённые внутригрупповым преобразованием (фиксированные эффекты панели).</summary>
    internal int AbsorbedParameters { get; init; }
}

/// <summary>Оценка одного коэффициента регрессии.</summary>
/// <param name="Name">Название переменной.</param>
/// <param name="Estimate">Оценка коэффициента.</param>
/// <param name="StandardError">Стандартная ошибка.</param>
/// <param name="TStatistic">Статистика Стьюдента.</param>
/// <param name="PValue">Двустороннее p-значение.</param>
/// <param name="ConfidenceLow">Нижняя граница 95-процентного интервала.</param>
/// <param name="ConfidenceHigh">Верхняя граница 95-процентного интервала.</param>
public sealed record Coefficient(
    string Name, double Estimate, double StandardError, double TStatistic,
    double PValue, double ConfidenceLow, double ConfidenceHigh)
{
    /// <summary>Значим ли коэффициент на уровне 5%.</summary>
    public bool IsSignificant => PValue < 0.05;

    /// <summary>Звёздочки значимости в принятой в статьях нотации.</summary>
    public string Stars =>
        PValue < 0.01 ? "***" : PValue < 0.05 ? "**" : PValue < 0.1 ? "*" : "";

    /// <summary>
    /// Таблица коэффициентов с именами: единственный переход от <see cref="CoefficientEstimate"/> ядра к эконометрической записи.
    /// </summary>
    /// <param name="names">Названия в порядке оценок.</param>
    /// <param name="estimates">Строки таблицы ядра.</param>
    internal static IReadOnlyList<Coefficient> Table(
        IReadOnlyList<string> names, IReadOnlyList<CoefficientEstimate> estimates)
    {
        var table = new List<Coefficient>(estimates.Count);
        for (int j = 0; j < estimates.Count; j++)
        {
            CoefficientEstimate e = estimates[j];
            table.Add(new Coefficient(names[j], e.Estimate, e.StandardError, e.Statistic, e.PValue, e.Low, e.High));
        }

        return table;
    }

    /// <summary>
    /// Таблица коэффициентов по оценкам и их ковариационной матрице (правило Д23): конечное число степеней
    /// свободы — Стьюдент (МНК-семейство), <see cref="double.PositiveInfinity"/> — нормальный закон
    /// (модели правдоподобия, ОММ, бутстреп).
    /// </summary>
    /// <param name="names">Названия в порядке оценок.</param>
    /// <param name="estimates">Оценки.</param>
    /// <param name="covariance">Ковариационная матрица; неположительная или NaN дисперсия даёт ошибку NaN, а не ноль.</param>
    /// <param name="degreesOfFreedom">Остаточные степени свободы или <see cref="double.PositiveInfinity"/>.</param>
    internal static IReadOnlyList<Coefficient> Table(
        IReadOnlyList<string> names, IReadOnlyList<double> estimates, Matrix covariance, double degreesOfFreedom)
    {
        var errors = new double[estimates.Count];
        for (int j = 0; j < errors.Length; j++)
        {
            double variance = j < covariance.Height ? covariance[j, j] : double.NaN;
            errors[j] = variance > 0 ? Math.Sqrt(variance) : double.NaN;
        }

        return Table(names, estimates, errors, degreesOfFreedom);
    }

    /// <summary>Таблица коэффициентов по оценкам и стандартным ошибкам (то же правило Д23).</summary>
    /// <param name="names">Названия в порядке оценок.</param>
    /// <param name="estimates">Оценки.</param>
    /// <param name="errors">Стандартные ошибки; неположительная ошибка заменяется на NaN — вывод о значимости не определён.</param>
    /// <param name="degreesOfFreedom">Остаточные степени свободы или <see cref="double.PositiveInfinity"/>.</param>
    internal static IReadOnlyList<Coefficient> Table(
        IReadOnlyList<string> names, IReadOnlyList<double> estimates, IReadOnlyList<double> errors, double degreesOfFreedom)
    {
        var values = new double[estimates.Count];
        var defined = new double[estimates.Count];
        for (int j = 0; j < values.Length; j++)
        {
            values[j] = estimates[j];
            defined[j] = errors[j] > 0 ? errors[j] : double.NaN;
        }

        return Table(names, CoefficientEstimate.Table(values, defined, degreesOfFreedom));
    }
}

/// <summary>Результат оценивания линейной регрессии.</summary>
public sealed record RegressionResult : IInterpretable
{
    /// <summary>Название модели для отчёта.</summary>
    public string Model { get; init; } = "МНК";

    /// <summary>Оценки коэффициентов.</summary>
    public IReadOnlyList<Coefficient> Coefficients { get; init; } = [];

    /// <summary>Остатки.</summary>
    public Vector Residuals { get; init; } = new(0);

    /// <summary>Расчётные значения отклика.</summary>
    public Vector Fitted { get; init; } = new(0);

    /// <summary>Коэффициент детерминации.</summary>
    public double RSquared { get; init; }

    /// <summary>Скорректированный коэффициент детерминации.</summary>
    public double AdjustedRSquared { get; init; }

    /// <summary>Статистика Фишера общей значимости.</summary>
    public double FStatistic { get; init; }

    /// <summary>Уровень значимости статистики Фишера.</summary>
    public double FPValue { get; init; } = 1;

    /// <summary>Стандартная ошибка регрессии.</summary>
    public double Sigma { get; init; }

    /// <summary>Логарифм правдоподобия в предположении нормальных ошибок.</summary>
    public double LogLikelihood { get; init; }

    /// <summary>Информационный критерий Акаике.</summary>
    public double Aic { get; init; }

    /// <summary>Информационный критерий Шварца.</summary>
    public double Bic { get; init; }

    /// <summary>Число наблюдений.</summary>
    public int Observations { get; init; }

    /// <summary>Число оценённых коэффициентов.</summary>
    public int Parameters { get; init; }

    /// <summary>Использованный способ оценки ковариационной матрицы.</summary>
    public RobustVariance Variance { get; init; }

    /// <summary>Ковариационная матрица коэффициентов.</summary>
    public Matrix CovarianceMatrix { get; init; } = new(1, 1);

    /// <summary>
    /// Предупреждения оценивания: линейная зависимость регрессоров (ранг матрицы плана меньше числа столбцов),
    /// сильная мультиколлинеарность.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Ковариация без множителя σ²: (XᵀWX)⁺ — для сравнения оценок при общей σ².</summary>
    internal Matrix NormalizedCovariance { get; init; } = new(0, 0);

    /// <summary>Ранг матрицы плана; меньше <see cref="Parameters"/> при линейной зависимости регрессоров.</summary>
    internal int Rank { get; init; }

    /// <summary>Число степеней свободы остатков.</summary>
    public int ResidualDegreesOfFreedom => Math.Max(1, Observations - Parameters);

    /// <summary>Значимые на уровне 5% коэффициенты, кроме свободного члена.</summary>
    public IReadOnlyList<Coefficient> Significant =>
        [.. Coefficients.Where(c => c.IsSignificant && c.Name != "const")];

    /// <inheritdoc />
    public Interpretation Interpret()
    {
        Coefficient? strongest = Coefficients
            .Where(c => c.Name != "const")
            .OrderByDescending(c => Math.Abs(c.TStatistic))
            .FirstOrDefault();

        int insignificant = Coefficients.Count(c => c.Name != "const" && !c.IsSignificant);
        bool robust = Variance != RobustVariance.Classical;

        var builder = new InterpretationBuilder($"Регрессия: {Model}")
            .Summary($"Оценено {Parameters} коэффициентов по {Observations} наблюдениям. " +
                     $"Модель объясняет {Fmt.Pct(RSquared, 1)} дисперсии отклика " +
                     $"(скорректированный {Fmt.Num(AdjustedRSquared, 3)}), совместная значимость " +
                     $"F = {Fmt.Num(FStatistic, 2)} при p = {Fmt.Num(FPValue, 4)}. " +
                     $"Стандартные ошибки: {VarianceName()}.")
            .Metric("R²", RSquared, null, "доля объяснённой дисперсии",
                RSquared > 0.5 ? MetricQuality.Good : MetricQuality.Neutral, 4)
            .Metric("Скорректированный R²", AdjustedRSquared, null,
                "с поправкой на число регрессоров", MetricQuality.Neutral, 4)
            .Metric("F-статистика", FStatistic, null,
                $"совместная значимость, p = {Fmt.Num(FPValue, 4)}",
                FPValue < 0.05 ? MetricQuality.Good : MetricQuality.Warning, 2)
            .Metric("Стандартная ошибка", Sigma, null, "разброс остатков", MetricQuality.Neutral, 4)
            .Metric("Наблюдений на параметр", (double)Observations / Math.Max(1, Parameters), null,
                "меньше десяти — модель переопределена",
                Observations >= 10 * Parameters ? MetricQuality.Good : MetricQuality.Warning, 1)
            .Metric("AIC", Aic, null, $"BIC {Fmt.Num(Bic, 1)}", MetricQuality.Neutral, 1);

        foreach (Coefficient coefficient in Coefficients)
        {
            builder.Metric(coefficient.Name, coefficient.Estimate, null,
                $"ст. ошибка {Fmt.Num(coefficient.StandardError, 4)}, t = {Fmt.Num(coefficient.TStatistic, 2)}, " +
                $"p = {Fmt.Num(coefficient.PValue, 4)} {coefficient.Stars}".TrimEnd(),
                coefficient.IsSignificant ? MetricQuality.Good : MetricQuality.Neutral, 4);
        }

        foreach (string warning in Warnings) builder.Warning(warning);

        return builder
            .FindingIf(strongest is not null,
                $"Сильнее всего связан с откликом регрессор «{strongest?.Name}»: коэффициент " +
                $"{Fmt.Num(strongest?.Estimate ?? 0, 4)} при t = {Fmt.Num(strongest?.TStatistic ?? 0, 2)}, " +
                $"интервал [{Fmt.Num(strongest?.ConfidenceLow ?? 0, 4)}; {Fmt.Num(strongest?.ConfidenceHigh ?? 0, 4)}].")
            .FindingIf(robust,
                $"Использованы устойчивые стандартные ошибки ({VarianceName()}). Оценки " +
                "коэффициентов от этого не меняются — меняется только их точность, " +
                "а значит и выводы о значимости.")
            .FindingIf(!robust,
                "Стандартные ошибки классические. Они верны только при постоянной дисперсии " +
                "ошибок и их независимости; обе предпосылки стоит проверить диагностикой.")
            .FindingIf(insignificant > 0,
                $"Незначимых регрессоров: {insignificant}. Незначимость означает нехватку " +
                "данных для различения эффекта с нулём, а не доказанное отсутствие эффекта.")
            .WarningIf(Observations < 10 * Parameters,
                $"На один параметр приходится меньше десяти наблюдений " +
                $"({Fmt.Num((double)Observations / Math.Max(1, Parameters), 1)}). " +
                "Оценки неустойчивы, доверительные интервалы широки.")
            .WarningIf(RSquared > 0.95,
                $"R² = {Fmt.Num(RSquared, 3)} подозрительно высок. Частые причины — " +
                "регрессор, механически связанный с откликом, или общий тренд у обеих переменных.")
            .Warning("Коэффициенты регрессии измеряют условную корреляцию, а не причинный " +
                     "эффект. Причинная интерпретация требует либо эксперимента, либо явной " +
                     "стратегии идентификации — инструментов, панельных эффектов, разрывного дизайна.")
            .Recommendation("Проверьте остатки диагностикой: гетероскедастичность и " +
                            "автокорреляция не смещают оценки, но делают классические " +
                            "стандартные ошибки неверными.")
            .Recommendation("Сравнивайте вложенные модели по информационным критериям, " +
                            "а не по R²: он растёт от любого добавленного регрессора.")
            .Build();
    }

    /// <summary>Читаемое название способа оценки ошибок.</summary>
    private string VarianceName() => Variance switch
    {
        RobustVariance.Classical => "классические",
        RobustVariance.Hc0 => "Уайта HC0",
        RobustVariance.Hc1 => "Уайта HC1",
        RobustVariance.Hc2 => "Уайта HC2",
        RobustVariance.Hc3 => "Уайта HC3",
        RobustVariance.NeweyWest => "Ньюи — Уэста",
        _ => "кластерные",
    };
}

/// <summary>
/// Линейная регрессия с устойчивыми стандартными ошибками.
/// </summary>
/// <remarks>
/// <para>
/// Оценка коэффициентов — обычный или взвешенный метод наименьших квадратов:
/// </para>
/// <code>
/// beta = (X' W X)^-1 X' W y
/// </code>
/// <para>
/// Способ оценки ковариационной матрицы задаётся отдельно и не влияет на сами
/// коэффициенты. Это ключевая мысль: гетероскедастичность и автокорреляция не
/// смещают оценки, но делают классические стандартные ошибки неверными, а
/// значит неверными становятся все выводы о значимости.
/// </para>
/// <para>
/// Сэндвич-оценка имеет общий вид
/// </para>
/// <code>
/// V = (X'X)^-1 * Omega * (X'X)^-1
/// </code>
/// <para>
/// где «начинка» <c>Omega</c> для HC0 равна <c>sum e_i^2 x_i x_i'</c>, для HC2 и
/// HC3 остатки делятся на <c>1-h_i</c> и <c>(1-h_i)^2</c>, для Ньюи — Уэста
/// добавляются взвешенные по Бартлетту автоковариации, а для кластерных ошибок
/// суммируются произведения групповых сумм.
/// </para>
/// <para>
/// Само вычисление — единственный МНК фреймворка <see cref="OrdinaryLeastSquares"/>: QR-разложение без
/// нормальных уравнений, решение наименьшей нормы при линейно зависимых столбцах (результат с предупреждением,
/// а не исключение), p-значения и интервалы по t(n − r) без подмены нормальным законом на больших выборках,
/// F при робастной ковариации — тест Вальда, взвешенный R² — от взвешенного среднего. Здесь — только
/// перевод настроек, имён и результата в эконометрические записи.
/// </para>
/// </remarks>
public static class LinearRegression
{
    /// <summary>Оценивает линейную регрессию.</summary>
    /// <param name="x">Матрица регрессоров без свободного члена.</param>
    /// <param name="y">Вектор отклика.</param>
    /// <param name="names">Названия регрессоров; при <c>null</c> подставляются <c>x1..xk</c>.</param>
    /// <param name="options">Настройки оценивания; при <c>null</c> берутся значения по умолчанию.</param>
    /// <returns>Коэффициенты, качество подгонки и ковариационная матрица.</returns>
    /// <exception cref="ArgumentNullException">Данные не заданы.</exception>
    /// <exception cref="ArgumentException">Размерности несогласованы или наблюдений не больше ранга матрицы плана.</exception>
    public static RegressionResult Fit(
        Matrix x, Vector y, IReadOnlyList<string>? names = null, RegressionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);

        options ??= new RegressionOptions();

        if (x.Height != y.Count)
            throw new ArgumentException("Число строк матрицы должно совпадать с длиной отклика.", nameof(y));

        int n = x.Height;
        int regressors = x.Width;
        int k = regressors + (options.AddIntercept ? 1 : 0);

        var design = new Matrix(n, k);
        int offset = options.AddIntercept ? 1 : 0;

        for (int i = 0; i < n; i++)
        {
            if (options.AddIntercept) design.Data[i * k] = 1;
            for (int j = 0; j < regressors; j++) design.Data[(i * k) + j + offset] = x[i, j];
        }

        var labels = new List<string>(k);
        if (options.AddIntercept) labels.Add("const");
        for (int j = 0; j < regressors; j++)
            labels.Add(names is not null && j < names.Count ? names[j] : $"x{j + 1}");

        return FitDesign(design, y, labels, options, "МНК");
    }

    /// <summary>Оценивает регрессию по уже собранной матрице плана.</summary>
    /// <param name="design">Матрица плана, включая свободный член, если он нужен.</param>
    /// <param name="response">Вектор отклика.</param>
    /// <param name="names">Названия столбцов матрицы плана.</param>
    /// <param name="options">Настройки оценивания.</param>
    /// <param name="model">Название модели для отчёта.</param>
    /// <returns>Результат оценивания.</returns>
    /// <exception cref="ArgumentException">Наблюдений не больше ранга матрицы плана или нет номеров кластеров.</exception>
    internal static RegressionResult FitDesign(
        Matrix design, Vector response, IReadOnlyList<string> names,
        RegressionOptions options, string model) =>
        FitDesignMany(design, [response], names, options, model)[0];

    /// <summary>
    /// Оценивает регрессии нескольких откликов на одну матрицу плана — одно разложение на все уравнения
    /// (<see cref="OrdinaryLeastSquares.FitMany"/>).
    /// </summary>
    internal static IReadOnlyList<RegressionResult> FitDesignMany(
        Matrix design, IReadOnlyList<Vector> responses, IReadOnlyList<string> names,
        RegressionOptions options, string model)
    {
        IReadOnlyList<LeastSquaresFit> fits = OrdinaryLeastSquares.FitMany(design, responses, CanonOptions(options, design.Height));

        var results = new RegressionResult[fits.Count];
        for (int r = 0; r < fits.Count; r++) results[r] = FromCanon(fits[r], design, names, options, model);
        return results;
    }

    /// <summary>Перевод результата канона в эконометрическую запись.</summary>
    private static RegressionResult FromCanon(
        LeastSquaresFit fit, Matrix design, IReadOnlyList<string> names, RegressionOptions options, string model)
    {
        int n = design.Height, k = design.Width;

        return new RegressionResult
        {
            Model = model,
            Coefficients = Coefficient.Table(names, fit.Table),
            Residuals = fit.Residuals,
            Fitted = fit.Fitted,

            // Прежние договорённости результата: без разброса отклика R² и F не определены — ноль и p = 1
            RSquared = double.IsNaN(fit.RSquared) ? 0 : fit.RSquared,
            AdjustedRSquared = double.IsNaN(fit.AdjustedRSquared) ? 0 : fit.AdjustedRSquared,
            FStatistic = double.IsNaN(fit.FStatistic) ? 0 : fit.FStatistic,
            FPValue = double.IsNaN(fit.FPValue) ? 1 : fit.FPValue,
            Sigma = Math.Sqrt(fit.Scale),
            LogLikelihood = fit.LogLikelihood,
            Aic = fit.Aic,
            Bic = fit.Bic,
            Observations = n,
            Parameters = k,
            Variance = options.Variance,
            CovarianceMatrix = fit.Covariance,
            NormalizedCovariance = fit.NormalizedCovariance,
            Rank = fit.Rank,
            Warnings = fit.Warnings,
        };
    }

    /// <summary>Переводит эконометрические настройки в настройки МНК ядра.</summary>
    private static LeastSquaresOptions CanonOptions(RegressionOptions options, int n)
    {
        Vector? weights = null;
        if (options.Weights is not null)
        {
            // Как прежде: недостающие веса — единичные, отрицательные — нулевые
            weights = new Vector(n);
            for (int i = 0; i < n; i++)
                weights[i] = i < options.Weights.Count ? Math.Max(options.Weights[i], 0) : 1;
        }

        int[]? clusters = null;
        if (options.Variance == RobustVariance.Clustered)
        {
            IReadOnlyList<int> given = options.Clusters
                ?? throw new ArgumentException("Для кластерных ошибок нужны идентификаторы кластеров.", nameof(options));

            // Наблюдения без номера кластера, как прежде, попадают в общий кластер 0
            clusters = new int[n];
            for (int i = 0; i < n; i++) clusters[i] = i < given.Count ? given[i] : 0;
        }

        return new LeastSquaresOptions
        {
            Weights = weights,
            Covariance = options.Variance switch
            {
                RobustVariance.Classical => CovarianceKind.Classical,
                RobustVariance.Hc0 => CovarianceKind.Hc0,
                RobustVariance.Hc1 => CovarianceKind.Hc1,
                RobustVariance.Hc2 => CovarianceKind.Hc2,
                RobustVariance.Hc3 => CovarianceKind.Hc3,
                RobustVariance.NeweyWest => CovarianceKind.NeweyWest,
                _ => CovarianceKind.Clustered,
            },
            Lags = options.Lags,
            Clusters = clusters,
            Ridge = options.Ridge,
            AbsorbedParameters = options.AbsorbedParameters,
        };
    }

    /// <summary>Преобразует массив в вектор фреймворка.</summary>
    internal static Vector ToVector(double[] values)
    {
        var vector = new Vector(values.Length);
        for (int i = 0; i < values.Length; i++) vector[i] = values[i];
        return vector;
    }
}
