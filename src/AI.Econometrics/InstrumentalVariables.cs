using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using AI.Insights;
using AI.Econometrics.Numerics;
using AI.Statistics;

namespace AI.Econometrics;

/// <summary>Диагностика первой ступени для одного эндогенного регрессора.</summary>
/// <param name="Variable">Название эндогенного регрессора.</param>
/// <param name="FStatistic">F-статистика исключённых инструментов.</param>
/// <param name="PValue">Уровень значимости.</param>
/// <param name="PartialRSquared">Частный коэффициент детерминации инструментов.</param>
public sealed record FirstStage(string Variable, double FStatistic, double PValue, double PartialRSquared)
{
    /// <summary>Слабы ли инструменты по правилу Стайгера — Стока.</summary>
    public bool IsWeak => FStatistic < 10;
}

/// <summary>Результат оценивания с инструментальными переменными.</summary>
public sealed record IvResult : IInterpretable
{
    /// <summary>Название метода.</summary>
    public string Model { get; init; } = "Двухшаговый МНК";

    /// <summary>Оценки коэффициентов структурного уравнения.</summary>
    public IReadOnlyList<Coefficient> Coefficients { get; init; } = [];

    /// <summary>Оценки того же уравнения обычным МНК — для сравнения.</summary>
    public IReadOnlyList<Coefficient> OrdinaryLeastSquares { get; init; } = [];

    /// <summary>Диагностика первой ступени по каждому эндогенному регрессору.</summary>
    public IReadOnlyList<FirstStage> FirstStages { get; init; } = [];

    /// <summary>Статистика теста на сверхидентифицирующие ограничения.</summary>
    public double OveridentificationStatistic { get; init; }

    /// <summary>Уровень значимости теста на сверхидентифицирующие ограничения.</summary>
    public double OveridentificationPValue { get; init; } = 1;

    /// <summary>Число избыточных инструментов.</summary>
    public int OveridentifyingRestrictions { get; init; }

    /// <summary>Статистика теста Хаусмана на эндогенность.</summary>
    public double HausmanStatistic { get; init; }

    /// <summary>Уровень значимости теста Хаусмана.</summary>
    public double HausmanPValue { get; init; } = 1;

    /// <summary>Остатки структурного уравнения.</summary>
    public Vector Residuals { get; init; } = new(0);

    /// <summary>Число наблюдений.</summary>
    public int Observations { get; init; }

    /// <summary>Есть ли хотя бы один слабый инструментальный набор.</summary>
    public bool HasWeakInstruments => FirstStages.Any(s => s.IsWeak);

    /// <inheritdoc />
    public Interpretation Interpret()
    {
        FirstStage? weakest = FirstStages.OrderBy(s => s.FStatistic).FirstOrDefault();

        Coefficient? iv = Coefficients.FirstOrDefault(c => c.Name != "const");
        Coefficient? ols = OrdinaryLeastSquares.FirstOrDefault(c => c.Name == iv?.Name);
        double gap = iv is not null && ols is not null ? iv.Estimate - ols.Estimate : 0;

        bool endogenous = HausmanPValue < 0.05;
        bool overidentified = OveridentifyingRestrictions > 0;

        var builder = new InterpretationBuilder($"Инструментальные переменные: {Model}")
            .Summary($"Оценено по {Observations} наблюдениям. Первая ступень: минимальная " +
                     $"F-статистика {Fmt.Num(weakest?.FStatistic ?? 0, 1)} " +
                     $"({(HasWeakInstruments ? "инструменты слабые" : "инструменты сильные")}). " +
                     $"Тест Хаусмана p = {Fmt.Num(HausmanPValue, 4)}: " +
                     $"{(endogenous ? "эндогенность подтверждается" : "эндогенность не подтверждается")}. " +
                     (overidentified
                         ? $"Сверхидентификация: p = {Fmt.Num(OveridentificationPValue, 4)}."
                         : "Модель точно идентифицирована, проверить инструменты нельзя."))
            .Metric("Минимальная F первой ступени", weakest?.FStatistic ?? 0, null,
                "порог Стайгера — Стока равен десяти",
                (weakest?.FStatistic ?? 0) >= 10 ? MetricQuality.Good : MetricQuality.Critical, 1)
            .Metric("Хаусман", HausmanStatistic, null,
                $"p = {Fmt.Num(HausmanPValue, 4)}; " +
                (endogenous ? "МНК смещён" : "разница с МНК статистически незначима"),
                endogenous ? MetricQuality.Warning : MetricQuality.Neutral, 3)
            .Metric("Сверхидентификация", OveridentificationStatistic, null,
                overidentified
                    ? $"{OveridentifyingRestrictions} избыточных инструментов, p = {Fmt.Num(OveridentificationPValue, 4)}"
                    : "тест недоступен: инструментов ровно столько же, сколько эндогенных регрессоров",
                overidentified && OveridentificationPValue < 0.05 ? MetricQuality.Critical : MetricQuality.Neutral, 3);

        foreach (Coefficient coefficient in Coefficients)
        {
            Coefficient? comparison = OrdinaryLeastSquares.FirstOrDefault(c => c.Name == coefficient.Name);

            builder.Metric(coefficient.Name, coefficient.Estimate, null,
                $"ст. ошибка {Fmt.Num(coefficient.StandardError, 4)}, p = {Fmt.Num(coefficient.PValue, 4)}" +
                (comparison is not null ? $"; МНК даёт {Fmt.Num(comparison.Estimate, 4)}" : ""),
                coefficient.IsSignificant ? MetricQuality.Good : MetricQuality.Neutral, 4);
        }

        foreach (FirstStage stage in FirstStages)
        {
            builder.Metric($"Первая ступень: {stage.Variable}", stage.FStatistic, null,
                $"частный R² {Fmt.Num(stage.PartialRSquared, 3)}, p = {Fmt.Num(stage.PValue, 4)}",
                stage.IsWeak ? MetricQuality.Critical : MetricQuality.Good, 1);
        }

        return builder
            .FindingIf(iv is not null && ols is not null,
                $"Оценка «{iv?.Name}» меняется с {Fmt.Num(ols?.Estimate ?? 0, 4)} по МНК " +
                $"до {Fmt.Num(iv?.Estimate ?? 0, 4)} с инструментами — сдвиг {Fmt.Num(gap, 4)}. " +
                "Именно ради этого сдвига инструменты и вводятся: он показывает величину " +
                "смещения от эндогенности.")
            .FindingIf(!endogenous,
                "Тест Хаусмана не отвергает экзогенность. Если так, МНК эффективнее: " +
                "инструментальная оценка состоятельна, но её стандартные ошибки заметно шире.")
            .FindingIf(overidentified && OveridentificationPValue >= 0.05,
                "Сверхидентифицирующие ограничения не отвергаются: инструменты согласованы " +
                "между собой. Это необходимое, но не достаточное условие их валидности.")
            .WarningIf(HasWeakInstruments,
                $"F-статистика первой ступени {Fmt.Num(weakest?.FStatistic ?? 0, 1)} ниже десяти. " +
                "При слабых инструментах двухшаговый МНК смещён в сторону МНК, а его " +
                "доверительные интервалы не имеют заявленного покрытия.")
            .WarningIf(overidentified && OveridentificationPValue < 0.05,
                "Сверхидентифицирующие ограничения отвергаются: как минимум один инструмент " +
                "коррелирован с ошибкой структурного уравнения либо модель неверно " +
                "специфицирована.")
            .Warning("Экзогенность инструментов статистически непроверяема при точной " +
                     "идентификации и проверяема лишь частично при сверхидентификации. " +
                     "Обоснование должно быть содержательным, а не эконометрическим.")
            .Recommendation("Всегда показывайте оценку МНК рядом с инструментальной: " +
                            "различие между ними — главный аргумент в пользу инструментов.")
            .Recommendation("Приводите F-статистику первой ступени в основной таблице. " +
                            "Без неё читатель не может судить о надёжности результата.")
            .Build();
    }
}

/// <summary>
/// Оценивание с инструментальными переменными: двухшаговый МНК и обобщённый
/// метод моментов.
/// </summary>
/// <remarks>
/// <para>
/// Задача возникает всюду, где регрессор определяется одновременно с откликом.
/// Классический пример — цена и спрос: наивная регрессия количества на цену
/// даёт положительный коэффициент, потому что и то и другое реагирует на
/// ненаблюдаемый спросовый шок.
/// </para>
/// <para>
/// Двухшаговый МНК проецирует эндогенные регрессоры на пространство
/// инструментов и экзогенных переменных:
/// </para>
/// <code>
/// P = Z (Z'Z)^-1 Z'
/// beta = (X' P X)^-1 X' P y
/// </code>
/// <para>
/// Остатки при этом считаются по фактическим, а не по спроецированным
/// регрессорам — иначе стандартные ошибки окажутся заниженными. Это самая
/// частая ошибка ручной реализации двухшагового МНК.
/// </para>
/// <para>
/// Обобщённый метод моментов обобщает эту схему на произвольную весовую
/// матрицу: двухшаговая версия использует оценку ковариации моментных условий,
/// что даёт эффективность при гетероскедастичности.
/// </para>
/// </remarks>
public static class InstrumentalVariables
{
    /// <summary>Оценивает структурное уравнение двухшаговым МНК.</summary>
    /// <param name="endogenous">Эндогенные регрессоры.</param>
    /// <param name="exogenous">Экзогенные регрессоры без свободного члена; может быть <c>null</c>.</param>
    /// <param name="instruments">Исключённые инструменты.</param>
    /// <param name="y">Отклик.</param>
    /// <param name="endogenousNames">Названия эндогенных регрессоров.</param>
    /// <param name="exogenousNames">Названия экзогенных регрессоров.</param>
    /// <param name="robust">Использовать ли устойчивые к гетероскедастичности ошибки.</param>
    /// <returns>Коэффициенты, диагностика первой ступени и тесты.</returns>
    /// <exception cref="ArgumentNullException">Данные не заданы.</exception>
    /// <exception cref="ArgumentException">Размерности несогласованы или инструментов меньше эндогенных регрессоров.</exception>
    public static IvResult TwoStage(
        Matrix endogenous, Matrix? exogenous, Matrix instruments, Vector y,
        IReadOnlyList<string>? endogenousNames = null,
        IReadOnlyList<string>? exogenousNames = null,
        bool robust = true)
    {
        ArgumentNullException.ThrowIfNull(endogenous);
        ArgumentNullException.ThrowIfNull(instruments);
        ArgumentNullException.ThrowIfNull(y);

        int n = y.Count;

        if (endogenous.Height != n || instruments.Height != n)
            throw new ArgumentException("Число наблюдений должно совпадать во всех блоках.", nameof(y));
        if (exogenous is not null && exogenous.Height != n)
            throw new ArgumentException("Число наблюдений должно совпадать во всех блоках.", nameof(exogenous));
        if (instruments.Width < endogenous.Width)
            throw new ArgumentException(
                "Инструментов должно быть не меньше, чем эндогенных регрессоров.", nameof(instruments));

        int exogenousCount = exogenous?.Width ?? 0;
        int k = 1 + exogenousCount + endogenous.Width;

        (Matrix x, Matrix z) = BuildBlocks(endogenous, exogenous, instruments);

        var names = new List<string> { "const" };
        for (int j = 0; j < exogenousCount; j++)
            names.Add(exogenousNames is not null && j < exogenousNames.Count ? exogenousNames[j] : $"w{j + 1}");
        for (int j = 0; j < endogenous.Width; j++)
            names.Add(endogenousNames is not null && j < endogenousNames.Count ? endogenousNames[j] : $"d{j + 1}");

        (Vector beta, Matrix covariance, Vector residuals, Matrix breadInverse) = Solve(x, z, y, robust);

        // Асимптотическая оценка (правило Д23): z и p по нормальному закону, как IV2SLS/linearmodels
        IReadOnlyList<Coefficient> coefficients = Coefficient.Table(names, beta, covariance, double.PositiveInfinity);

        // Обычный МНК на тех же данных — контраст, ради которого всё и делается
        var options = new RegressionOptions
        {
            Variance = robust ? RobustVariance.Hc1 : RobustVariance.Classical,
            AddIntercept = false,
        };

        RegressionResult ols = LinearRegression.FitDesign(x, y, names, options, "МНК");

        int restrictions = Math.Max(0, instruments.Width - endogenous.Width);
        double sargan = restrictions > 0 ? Sargan(z, residuals) : 0;
        (double hausman, double hausmanP) = Hausman(x, z, y, beta, breadInverse, 1 + exogenousCount);

        return new IvResult
        {
            Coefficients = coefficients,
            OrdinaryLeastSquares = ols.Coefficients,
            FirstStages = FirstStageDiagnostics(z, endogenous, exogenousCount, endogenousNames),
            OveridentificationStatistic = sargan,
            OveridentificationPValue = restrictions > 0
                ? Distributions.ChiSquarePValue(sargan, restrictions)
                : 1,
            OveridentifyingRestrictions = restrictions,
            HausmanStatistic = hausman,
            HausmanPValue = hausmanP,
            Residuals = residuals,
            Observations = n,
        };
    }

    /// <summary>Оценивает структурное уравнение двухшаговым обобщённым методом моментов.</summary>
    /// <param name="endogenous">Эндогенные регрессоры.</param>
    /// <param name="exogenous">Экзогенные регрессоры без свободного члена.</param>
    /// <param name="instruments">Исключённые инструменты.</param>
    /// <param name="y">Отклик.</param>
    /// <param name="endogenousNames">Названия эндогенных регрессоров.</param>
    /// <param name="exogenousNames">Названия экзогенных регрессоров.</param>
    /// <returns>Коэффициенты и статистика Хансена.</returns>
    /// <exception cref="ArgumentNullException">Данные не заданы.</exception>
    public static IvResult GeneralizedMethodOfMoments(
        Matrix endogenous, Matrix? exogenous, Matrix instruments, Vector y,
        IReadOnlyList<string>? endogenousNames = null,
        IReadOnlyList<string>? exogenousNames = null)
    {
        IvResult first = TwoStage(endogenous, exogenous, instruments, y, endogenousNames, exogenousNames);

        int n = y.Count;
        int exogenousCount = exogenous?.Width ?? 0;
        int k = 1 + exogenousCount + endogenous.Width;
        int instrumentCount = 1 + exogenousCount + instruments.Width;

        (Matrix x, Matrix z) = BuildBlocks(endogenous, exogenous, instruments);

        // Вторая ступень: весовая матрица из моментных условий первой, Σ u²·z·zᵀ
        var squared = new Vector(n);
        for (int i = 0; i < n; i++) squared[i] = first.Residuals[i] * first.Residuals[i];

        // Весовая матрица симметрична: Холецкий вместо обращения. Обратная нужна сама —
        // в «хлебе» и в квадратичной форме Хансена, — поэтому строится один раз по множителю
        if (!CholeskyDecomposition.TryDecompose(z.Gram(squared), out Matrix weightFactor))
            throw new ArgumentException("Моментные условия вырождены.", nameof(instruments));

        Matrix weightInverse = CholeskyDecomposition.InverseFromFactor(weightFactor);

        Matrix ztx = z.Transpose() * x;
        Vector zty = z.TransposeMultiply(y);

        Matrix left = ztx.Transpose() * weightInverse;
        Matrix bread = left * ztx;

        if (!CholeskyDecomposition.TryDecompose(bread, out Matrix breadFactor))
            throw new ArgumentException("Матрица моментов вырождена.", nameof(instruments));

        Vector beta = CholeskyDecomposition.SolveFactored(breadFactor, left.MulMatrOnVectColumn(zty));
        Matrix breadInverse = CholeskyDecomposition.InverseFromFactor(breadFactor);

        Vector fitted = x.MulMatrOnVectColumn(beta);
        var residuals = new Vector(n);
        for (int i = 0; i < n; i++) residuals[i] = y[i] - fitted[i];

        // Статистика Хансена: n умножить на минимизированную квадратичную форму
        double hansen = weightInverse.QuadraticForm(z.TransposeMultiply(residuals));
        int restrictions = instrumentCount - k;

        var names = new List<string> { "const" };
        for (int j = 0; j < exogenousCount; j++)
            names.Add(exogenousNames is not null && j < exogenousNames.Count ? exogenousNames[j] : $"w{j + 1}");
        for (int j = 0; j < endogenous.Width; j++)
            names.Add(endogenousNames is not null && j < endogenousNames.Count ? endogenousNames[j] : $"d{j + 1}");

        return first with
        {
            Model = "Обобщённый метод моментов",
            Coefficients = Coefficient.Table(names, beta, breadInverse, double.PositiveInfinity),
            OveridentificationStatistic = hansen,
            OveridentificationPValue = restrictions > 0
                ? Distributions.ChiSquarePValue(hansen, restrictions)
                : 1,
            OveridentifyingRestrictions = Math.Max(0, restrictions),
            Residuals = residuals,
        };
    }

    /// <summary>
    /// Матрица плана <c>[1, W, D]</c> и матрица инструментов <c>[1, W, Z]</c>: экзогенные регрессоры
    /// инструментируют сами себя.
    /// </summary>
    private static (Matrix X, Matrix Z) BuildBlocks(Matrix endogenous, Matrix? exogenous, Matrix instruments)
    {
        int n = endogenous.Height;
        int exogenousCount = exogenous?.Width ?? 0;
        int k = 1 + exogenousCount + endogenous.Width;
        int m = 1 + exogenousCount + instruments.Width;

        var x = new Matrix(n, k);
        var z = new Matrix(n, m);

        for (int i = 0; i < n; i++)
        {
            x[i, 0] = 1;
            z[i, 0] = 1;

            for (int j = 0; j < exogenousCount; j++)
            {
                x[i, 1 + j] = exogenous![i, j];
                z[i, 1 + j] = exogenous[i, j];
            }

            for (int j = 0; j < endogenous.Width; j++) x[i, 1 + exogenousCount + j] = endogenous[i, j];
            for (int j = 0; j < instruments.Width; j++) z[i, 1 + exogenousCount + j] = instruments[i, j];
        }

        return (x, z);
    }

    /// <summary>
    /// Решает систему двухшагового МНК: коэффициенты, их ковариация, остатки и (XᵀP_ZX)⁻¹ — ковариация без множителя σ².
    /// </summary>
    private static (Vector Beta, Matrix Covariance, Vector Residuals, Matrix BreadInverse) Solve(
        Matrix x, Matrix z, Vector y, bool robust)
    {
        int n = x.Height, k = x.Width;

        // ZᵀZ симметрична: Холецкий. Обратная нужна сама — она даёт коэффициенты проекции
        // Π = (ZᵀZ)⁻¹ZᵀX, — поэтому строится один раз по множителю
        if (!CholeskyDecomposition.TryDecompose(z.Gram(), out Matrix instrumentFactor))
            throw new ArgumentException("Матрица инструментов вырождена.", nameof(z));

        Matrix ztzInverse = CholeskyDecomposition.InverseFromFactor(instrumentFactor);

        Matrix ztx = z.Transpose() * x;
        Vector zty = z.TransposeMultiply(y);

        // left = XᵀZ(ZᵀZ)⁻¹ = Πᵀ, хлеб XᵀP_ZX = Πᵀ·ZᵀX симметричен и положительно определён
        Matrix left = ztx.Transpose() * ztzInverse;
        Matrix bread = left * ztx;

        if (!CholeskyDecomposition.TryDecompose(bread, out Matrix breadFactor))
            throw new ArgumentException(
                "Структурное уравнение не идентифицировано: проверьте инструменты.", nameof(z));

        Vector beta = CholeskyDecomposition.SolveFactored(breadFactor, left.MulMatrOnVectColumn(zty));
        Matrix breadInverse = CholeskyDecomposition.InverseFromFactor(breadFactor);

        // Остатки считаются по фактическим регрессорам, а не по спроецированным
        Vector fitted = x.MulMatrOnVectColumn(beta);
        var residuals = new Vector(n);
        for (int i = 0; i < n; i++) residuals[i] = y[i] - fitted[i];

        Matrix covariance;

        if (robust)
        {
            // Спроецированные регрессоры P_Z·X = Z·Π без проектора n×n
            Matrix xHat = z * left.Transpose();

            var squared = new Vector(n);
            for (int i = 0; i < n; i++) squared[i] = residuals[i] * residuals[i];

            covariance = breadInverse * xHat.Gram(squared) * breadInverse;
        }
        else
        {
            double rss = residuals.Sum(e => e * e);
            double sigmaSquared = rss / Math.Max(1, n - k);

            covariance = breadInverse * sigmaSquared;
        }

        return (beta, covariance, residuals, breadInverse);
    }

    /// <summary>F-статистики исключённых инструментов по каждому эндогенному регрессору.</summary>
    private static IReadOnlyList<FirstStage> FirstStageDiagnostics(
        Matrix z, Matrix endogenous, int exogenousCount, IReadOnlyList<string>? names)
    {
        int n = z.Height;
        int total = z.Width;
        int excluded = total - 1 - exogenousCount;
        var stages = new List<FirstStage>(endogenous.Width);

        var full = new List<string>();
        for (int j = 0; j < total; j++) full.Add($"z{j}");

        // Ограниченная модель — только свободный член и экзогенные регрессоры, одна на все ступени
        var restricted = new Matrix(n, 1 + exogenousCount);
        var restrictedNames = new List<string> { "const" };
        for (int j = 0; j < exogenousCount; j++) restrictedNames.Add($"w{j + 1}");

        for (int i = 0; i < n; i++)
            for (int j = 0; j < 1 + exogenousCount; j++) restricted[i, j] = z[i, j];

        for (int e = 0; e < endogenous.Width; e++)
        {
            Vector response = endogenous.GetVector(e, 0);

            RegressionResult unrestricted = LinearRegression.FitDesign(
                z, response, full, new RegressionOptions { AddIntercept = false }, "первая ступень");

            RegressionResult baseline = LinearRegression.FitDesign(
                restricted, response, restrictedNames,
                new RegressionOptions { AddIntercept = false }, "без инструментов");

            double rssFull = 0, rssBase = 0;
            for (int i = 0; i < n; i++)
            {
                rssFull += unrestricted.Residuals[i] * unrestricted.Residuals[i];
                rssBase += baseline.Residuals[i] * baseline.Residuals[i];
            }

            int df = n - total;
            (double f, double p) = excluded > 0 && df > 0 && rssFull > 0
                ? FTest(StatInference.NestedFTest(rssBase, rssFull, excluded, df))
                : (0, double.NaN);

            double partial = rssBase > 0 ? (rssBase - rssFull) / rssBase : 0;

            stages.Add(new FirstStage(
                names is not null && e < names.Count ? names[e] : $"d{e + 1}",
                f, p, partial));
        }

        return stages;
    }

    /// <summary>Статистика Саргана на сверхидентифицирующие ограничения.</summary>
    private static double Sargan(Matrix z, Vector residuals)
    {
        int n = z.Height, m = z.Width;
        var names = new List<string>();
        for (int j = 0; j < m; j++) names.Add($"z{j}");

        RegressionResult auxiliary = LinearRegression.FitDesign(
            z, residuals, names, new RegressionOptions { AddIntercept = false }, "Сарган");

        return n * auxiliary.RSquared;
    }

    /// <summary>Статистика и p-значение F-теста ядра.</summary>
    private static (double F, double P) FTest(StatInference.TestResult test) => (test.Statistic, test.PValue);

    /// <summary>
    /// Тест Хаусмана на эндогенность: полная матрица по коэффициентам при эндогенных регрессорах.
    /// </summary>
    /// <remarks>
    /// <para>
    /// H = dᵀ·[σ²·((XᵀP_ZX)⁻¹ − (XᵀX)⁻¹)]⁺·d по блоку эндогенных регрессоров, d = b_2МНК − b_МНК, χ² со степенями
    /// свободы, равными рангу разности (<see cref="StatInference.HausmanTest"/>). Общая σ² — из регрессии y на X и
    /// остатки первых ступеней: при ней контраст Хаусмана численно совпадает с регрессионным тестом
    /// Дарбина — Ву — Хаусмана (на стенде разведки 61.23 при df = 1).
    /// </para>
    /// <para>
    /// Прежде статистика собиралась по диагонали, каждая ковариация — со своей σ, коэффициенты с
    /// неположительной разностью дисперсий выбрасывались, а степени свободы равнялись числу оставшихся
    /// (на стенде 45.36). Контраст предполагает эффективность МНК при гипотезе, то есть гомоскедастичность,
    /// поэтому устойчивые ковариации в него не подставляются: тест один и тот же при любой настройке ошибок.
    /// </para>
    /// </remarks>
    private static (double Statistic, double PValue) Hausman(
        Matrix x, Matrix z, Vector y, Vector ivBeta, Matrix ivBreadInverse, int firstEndogenous)
    {
        int n = x.Height, k = x.Width, m = k - firstEndogenous;

        LeastSquaresFit ols = OrdinaryLeastSquares.Fit(x, y);

        // Остатки первых ступеней: эндогенные регрессоры на все инструменты
        var augmented = new Matrix(n, k + m);
        for (int i = 0; i < n; i++)
            for (int j = 0; j < k; j++) augmented[i, j] = x[i, j];

        for (int e = 0; e < m; e++)
        {
            Vector stage = OrdinaryLeastSquares.Fit(z, x.GetVector(firstEndogenous + e, 0)).Residuals;
            for (int i = 0; i < n; i++) augmented[i, k + e] = stage[i];
        }

        double scale = OrdinaryLeastSquares.Fit(augmented, y).Scale;

        // (XᵀX)⁻¹ — классическая ковариация МНК без множителя σ²
        var consistent = new Vector(m);
        var efficient = new Vector(m);
        var consistentCovariance = new Matrix(m, m);
        var efficientCovariance = new Matrix(m, m);

        for (int a = 0; a < m; a++)
        {
            int row = firstEndogenous + a;
            consistent[a] = ivBeta[row];
            efficient[a] = ols.Coefficients[row];

            for (int b = 0; b < m; b++)
            {
                int column = firstEndogenous + b;
                consistentCovariance[a, b] = scale * ivBreadInverse[row, column];
                efficientCovariance[a, b] = scale * ols.Covariance[row, column] / ols.Scale;
            }
        }

        (StatInference.TestResult test, int df) =
            StatInference.HausmanTest(consistent, efficient, consistentCovariance, efficientCovariance);

        return df > 0 ? (test.Statistic, test.PValue) : (double.NaN, double.NaN);
    }
}
