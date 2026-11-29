using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.Insights;
using AI.Econometrics.Numerics;
using AI.HighLevelFunctions;
using AI.Statistics;

namespace AI.Econometrics;

/// <summary>Модель с ограниченной зависимой переменной.</summary>
public enum LimitedDependentModel
{
    /// <summary>Логит: бинарный отклик, логистическая функция связи.</summary>
    Logit,

    /// <summary>Пробит: бинарный отклик, нормальная функция связи.</summary>
    Probit,

    /// <summary>Тобит: отклик цензурирован снизу.</summary>
    Tobit,

    /// <summary>Пуассоновская регрессия для счётных данных.</summary>
    Poisson,

    /// <summary>Отрицательная биномиальная регрессия: счётные данные со сверхдисперсией.</summary>
    NegativeBinomial,
}

/// <summary>Результат оценивания модели с ограниченной зависимой переменной.</summary>
public sealed record LimitedDependentResult : IInterpretable
{
    /// <summary>Тип модели.</summary>
    public LimitedDependentModel Model { get; init; }

    /// <summary>Оценки коэффициентов.</summary>
    public IReadOnlyList<Coefficient> Coefficients { get; init; } = [];

    /// <summary>Средние предельные эффекты регрессоров на отклик.</summary>
    public IReadOnlyList<(string Variable, double Effect)> MarginalEffects { get; init; } = [];

    /// <summary>Логарифм правдоподобия модели.</summary>
    public double LogLikelihood { get; init; }

    /// <summary>Логарифм правдоподобия модели только со свободным членом.</summary>
    public double NullLogLikelihood { get; init; }

    /// <summary>Псевдо-R² Макфаддена.</summary>
    public double McFaddenRSquared => AI.ClassicMath.AlgorithmAnalysis.MetricsForRegression.McFaddenRSquared(LogLikelihood, NullLogLikelihood);

    /// <summary>Информационный критерий Акаике.</summary>
    public double Aic { get; init; }

    /// <summary>Информационный критерий Шварца.</summary>
    public double Bic { get; init; }

    /// <summary>Расчётные значения отклика или вероятности.</summary>
    public Vector Fitted { get; init; } = new(0);

    /// <summary>Оценка масштабного параметра: сигма в тобите, альфа в отрицательной биномиальной.</summary>
    public double ScaleParameter { get; init; }

    /// <summary>Доля верно классифицированных наблюдений для бинарных моделей.</summary>
    public double Accuracy { get; init; }

    /// <summary>Число наблюдений.</summary>
    public int Observations { get; init; }

    /// <summary>Доля цензурированных наблюдений в тобите.</summary>
    public double CensoredShare { get; init; }

    /// <summary>Сошёлся ли алгоритм оценивания.</summary>
    public bool Converged { get; init; }

    /// <summary>Предупреждения оценивания: необратимый гессиан (ошибки не определены), отсутствие сходимости.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <inheritdoc />
    public Interpretation Interpret()
    {
        Coefficient? strongest = Coefficients
            .Where(c => c.Name != "const")
            .OrderByDescending(c => Math.Abs(c.TStatistic))
            .FirstOrDefault();

        (string Variable, double Effect) largestEffect = MarginalEffects
            .OrderByDescending(e => Math.Abs(e.Effect))
            .FirstOrDefault();

        bool binary = Model is LimitedDependentModel.Logit or LimitedDependentModel.Probit;
        bool count = Model is LimitedDependentModel.Poisson or LimitedDependentModel.NegativeBinomial;

        var builder = new InterpretationBuilder($"Модель ограниченного отклика: {ModelName()}")
            .Summary($"Оценено по {Observations} наблюдениям. Псевдо-R² Макфаддена " +
                     $"{Fmt.Num(McFaddenRSquared, 3)}, логарифм правдоподобия " +
                     $"{Fmt.Num(LogLikelihood, 1)} против {Fmt.Num(NullLogLikelihood, 1)} " +
                     "у модели без регрессоров. " +
                     (binary ? $"Доля верных классификаций {Fmt.Pct(Accuracy, 1)}." : "") +
                     (Model == LimitedDependentModel.Tobit
                         ? $"Цензурировано {Fmt.Pct(CensoredShare, 1)} наблюдений."
                         : ""))
            .Metric("Псевдо-R²", McFaddenRSquared, null,
                "значения 0,2-0,4 у Макфаддена соответствуют хорошей подгонке",
                McFaddenRSquared > 0.2 ? MetricQuality.Good : MetricQuality.Neutral, 4)
            .Metric("Логарифм правдоподобия", LogLikelihood, null,
                $"AIC {Fmt.Num(Aic, 1)}, BIC {Fmt.Num(Bic, 1)}", MetricQuality.Neutral, 2)
            .Metric("Наблюдений", Observations, null,
                $"{Coefficients.Count} параметров", MetricQuality.Neutral, 0);

        if (binary)
        {
            builder.Metric("Точность классификации", Accuracy, null,
                "доля верных предсказаний при пороге 0,5",
                Accuracy > 0.7 ? MetricQuality.Good : MetricQuality.Neutral, 3);
        }

        if (Model == LimitedDependentModel.Tobit)
        {
            builder
                .Metric("Сигма", ScaleParameter, null, "разброс латентной переменной",
                    MetricQuality.Neutral, 4)
                .Metric("Доля цензурированных", CensoredShare, null,
                    "наблюдения на границе", MetricQuality.Neutral, 3);
        }

        if (Model == LimitedDependentModel.NegativeBinomial)
        {
            builder.Metric("Параметр сверхдисперсии", ScaleParameter, null,
                ScaleParameter > 0.1
                    ? "дисперсия заметно превышает среднее — Пуассон неприменим"
                    : "сверхдисперсия невелика",
                ScaleParameter > 0.1 ? MetricQuality.Warning : MetricQuality.Good, 4);
        }

        foreach (Coefficient coefficient in Coefficients)
        {
            builder.Metric(coefficient.Name, coefficient.Estimate, null,
                $"ст. ошибка {Fmt.Num(coefficient.StandardError, 4)}, p = {Fmt.Num(coefficient.PValue, 4)} " +
                coefficient.Stars,
                coefficient.IsSignificant ? MetricQuality.Good : MetricQuality.Neutral, 4);
        }

        foreach ((string variable, double effect) in MarginalEffects)
        {
            builder.Metric($"Предельный эффект: {variable}", effect, null,
                "среднее изменение отклика при единичном изменении регрессора",
                MetricQuality.Unknown, 5);
        }

        foreach (string warning in Warnings) builder.Warning(warning);

        return builder
            .FindingIf(strongest is not null,
                $"Сильнее всего связан с откликом регрессор «{strongest?.Name}» " +
                $"(t = {Fmt.Num(strongest?.TStatistic ?? 0, 2)}).")
            .FindingIf(largestEffect.Variable is not null,
                $"Наибольший предельный эффект у «{largestEffect.Variable}»: " +
                $"{Fmt.Num(largestEffect.Effect, 5)}. Интерпретировать нужно именно " +
                "предельные эффекты, а не коэффициенты — последние измеряются " +
                "в шкале латентной переменной и напрямую несопоставимы.")
            .FindingIf(count,
                "В счётных моделях коэффициент означает изменение логарифма ожидаемого " +
                "числа событий: экспонента от него даёт мультипликатор.")
            .FindingIf(Model == LimitedDependentModel.NegativeBinomial && ScaleParameter > 0.1,
                $"Параметр сверхдисперсии {Fmt.Num(ScaleParameter, 3)} значимо отличен от нуля. " +
                "Пуассоновская модель на этих данных занижает стандартные ошибки.")
            .FindingIf(Model == LimitedDependentModel.Tobit,
                $"Цензурировано {Fmt.Pct(CensoredShare, 1)} наблюдений. Обычный МНК на таких " +
                "данных смещает коэффициенты к нулю тем сильнее, чем больше эта доля.")
            .WarningIf(!Converged,
                "Алгоритм оценивания не сошёлся. Результат ненадёжен: проверьте " +
                "коллинеарность регрессоров и масштаб переменных.")
            .WarningIf(binary && Accuracy > 0.99,
                "Почти идеальная классификация обычно означает полное разделение выборки. " +
                "В этом случае оценки максимального правдоподобия не существуют, " +
                "а численный алгоритм останавливается на произвольно больших значениях.")
            .Warning("Коэффициенты нелинейных моделей нельзя сравнивать между выборками " +
                     "и между моделями напрямую: они смешаны с масштабом ненаблюдаемой " +
                     "ошибки. Сравнивайте предельные эффекты.")
            .Recommendation("Приводите в отчёте предельные эффекты вместе с коэффициентами: " +
                            "содержательный вывод делается только по ним.")
            .Recommendation("Для счётных данных сначала проверяйте сверхдисперсию: " +
                            "выбор между Пуассоном и отрицательной биномиальной решается ею, " +
                            "а не качеством подгонки.")
            .Build();
    }

    /// <summary>Читаемое название модели.</summary>
    private string ModelName() => Model switch
    {
        LimitedDependentModel.Logit => "логит",
        LimitedDependentModel.Probit => "пробит",
        LimitedDependentModel.Tobit => "тобит",
        LimitedDependentModel.Poisson => "пуассоновская регрессия",
        _ => "отрицательная биномиальная регрессия",
    };
}

/// <summary>
/// Модели с ограниченной зависимой переменной: бинарный выбор, цензурированный
/// отклик и счётные данные.
/// </summary>
/// <remarks>
/// <para>
/// Обычный МНК на таких данных даёт предсказания вне допустимого множества —
/// отрицательные вероятности, дробные счётчики, значения ниже границы
/// цензурирования — и смещает оценки. Все модели здесь оцениваются методом
/// максимального правдоподобия, поэтому p-значения и интервалы коэффициентов —
/// по нормальному закону (как в statsmodels), а не по Стьюденту. Логит — общий
/// для фреймворка <see cref="BinaryLogit"/>; при необратимом гессиане ошибки
/// любой модели не определены (NaN), а причина видна в предупреждениях.
/// </para>
/// <para>
/// Логит и пробит отличаются функцией связи: логистическая против нормальной.
/// Практически они дают почти одинаковые предельные эффекты; коэффициенты
/// различаются масштабом примерно в 1,6 раза, поэтому сравнивать нужно именно
/// предельные эффекты.
/// </para>
/// <para>
/// Тобит описывает отклик, наблюдаемый только выше порога:
/// </para>
/// <code>
/// y* = x'beta + e,   y = max(y*, c)
/// </code>
/// <para>
/// Пуассоновская модель предполагает равенство среднего и дисперсии. Когда оно
/// нарушено, оценки остаются состоятельными, но стандартные ошибки занижены, и
/// нужна отрицательная биномиальная с дополнительным параметром сверхдисперсии.
/// </para>
/// </remarks>
public static class LimitedDependent
{
    private const int MaxIterations = 200;
    private const double Tolerance = 1e-10;

    /// <summary>Оценивает модель с ограниченной зависимой переменной.</summary>
    /// <param name="x">Матрица регрессоров без свободного члена.</param>
    /// <param name="y">Отклик: доли нуля и единицы для бинарных моделей, счётчик или цензурированная величина.</param>
    /// <param name="model">Тип модели.</param>
    /// <param name="names">Названия регрессоров.</param>
    /// <param name="censorPoint">Точка цензурирования для тобита.</param>
    /// <returns>Коэффициенты, предельные эффекты и качество подгонки.</returns>
    /// <exception cref="ArgumentNullException">Данные не заданы.</exception>
    /// <exception cref="ArgumentException">Размерности несогласованы или отклик не подходит модели.</exception>
    public static LimitedDependentResult Fit(
        Matrix x, Vector y, LimitedDependentModel model,
        IReadOnlyList<string>? names = null, double censorPoint = 0)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);

        if (x.Height != y.Count)
            throw new ArgumentException("Число строк матрицы должно совпадать с длиной отклика.", nameof(y));

        int n = x.Height, k = x.Width + 1;
        if (n <= k) throw new ArgumentException("Наблюдений должно быть больше числа параметров.", nameof(x));

        var design = new Matrix(n, k);
        var response = new Vector(n);

        for (int i = 0; i < n; i++)
        {
            design[i, 0] = 1;
            for (int j = 0; j < x.Width; j++) design[i, j + 1] = x[i, j];
            response[i] = y[i];
        }

        var labels = new List<string> { "const" };
        for (int j = 0; j < x.Width; j++)
            labels.Add(names is not null && j < names.Count ? names[j] : $"x{j + 1}");

        return model switch
        {
            LimitedDependentModel.Logit => FitLogit(design, response, labels),
            LimitedDependentModel.Probit => FitProbit(design, response, labels),
            LimitedDependentModel.Tobit => FitTobit(design, response, labels, censorPoint),
            LimitedDependentModel.Poisson => FitCount(design, response, labels, alpha: 0),
            _ => FitNegativeBinomial(design, response, labels),
        };
    }

    /// <summary>Логит — через единственный логит ядра <see cref="BinaryLogit"/>.</summary>
    private static LimitedDependentResult FitLogit(Matrix design, Vector y, IReadOnlyList<string> names)
    {
        int n = design.Height, k = design.Width;

        LogitFit fit = BinaryLogit.Fit(design, y, maxIterations: MaxIterations, tolerance: Tolerance);

        int correct = 0;
        double density = 0;
        for (int i = 0; i < n; i++)
        {
            double probability = fit.Probabilities[i];
            if ((probability >= 0.5 ? 1 : 0) == (int)y[i]) correct++;
            density += probability * (1 - probability);
        }

        // Средний предельный эффект логита: β_j · среднее p(1 − p)
        var effects = new List<(string, double)>();
        for (int j = 1; j < k; j++) effects.Add((names[j], density / n * fit.Coefficients[j]));

        return new LimitedDependentResult
        {
            Model = LimitedDependentModel.Logit,
            Coefficients = Coefficient.Table(names, fit.Table),
            MarginalEffects = effects,
            LogLikelihood = fit.LogLikelihood,
            NullLogLikelihood = fit.NullLogLikelihood,
            Aic = fit.Aic,
            Bic = fit.Bic,
            Fitted = fit.Probabilities,
            Accuracy = (double)correct / n,
            Observations = n,
            Converged = fit.Converged,
            Warnings = fit.Warnings,
        };
    }

    /// <summary>Пробит методом Ньютона.</summary>
    private static LimitedDependentResult FitProbit(Matrix design, Vector y, IReadOnlyList<string> names)
    {
        int n = design.Height, k = design.Width;

        foreach (double value in y)
            if (value is not (0 or 1))
                throw new ArgumentException("Бинарный отклик должен состоять из нулей и единиц.", nameof(y));

        var beta = new double[k];
        double mean = y.Average();
        beta[0] = EconMath.NormalInv(Math.Clamp(mean, 1e-6, 1 - 1e-6));

        bool converged = false;
        Matrix? information = null;

        for (int iteration = 0; iteration < MaxIterations; iteration++)
        {
            var gradient = new double[k];
            var hessian = new Matrix(k, k);

            for (int i = 0; i < n; i++)
            {
                double index = 0;
                for (int j = 0; j < k; j++) index += design[i, j] * beta[j];

                double probability = Math.Clamp(EconMath.NormalCdf(index), 1e-12, 1 - 1e-12);
                double density = EconMath.NormalPdf(index);
                double weight = density * density / (probability * (1 - probability));
                double score = (y[i] - probability) * density / (probability * (1 - probability));

                for (int a = 0; a < k; a++)
                {
                    gradient[a] += design[i, a] * score;
                    for (int b = 0; b < k; b++) hessian[a, b] += weight * design[i, a] * design[i, b];
                }
            }

            // Информационная матрица XᵀWX симметрична: шаг Ньютона — решение через Холецкого, без гребня
            if (!CholeskyDecomposition.TryDecompose(hessian, out Matrix factor)) break;

            information = factor;
            Vector step = CholeskyDecomposition.SolveFactored(factor, gradient);

            double magnitude = 0;
            for (int j = 0; j < k; j++)
            {
                // Демпфирование шага не даёт методу разойтись при почти полном
                // разделении выборки
                double bounded = Math.Clamp(step[j], -2, 2);
                beta[j] += bounded;
                magnitude += Math.Abs(bounded);
            }

            if (magnitude < Tolerance) { converged = true; break; }
        }

        var fitted = new Vector(n);
        double logLikelihood = 0;
        int correct = 0;

        for (int i = 0; i < n; i++)
        {
            double index = 0;
            for (int j = 0; j < k; j++) index += design[i, j] * beta[j];

            double probability = Math.Clamp(EconMath.NormalCdf(index), 1e-12, 1 - 1e-12);

            fitted[i] = probability;
            logLikelihood += (y[i] * Math.Log(Math.Max(probability, 1e-300)))
                + ((1 - y[i]) * Math.Log(Math.Max(1 - probability, 1e-300)));

            if ((probability >= 0.5 ? 1 : 0) == (int)y[i]) correct++;
        }

        double share = Math.Clamp(y.Average(), 1e-9, 1 - 1e-9);
        double nullLogLikelihood = n * ((share * Math.Log(share)) + ((1 - share) * Math.Log(1 - share)));

        var effects = new List<(string, double)>();
        for (int j = 1; j < k; j++)
        {
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                double index = 0;
                for (int c = 0; c < k; c++) index += design[i, c] * beta[c];

                sum += EconMath.NormalPdf(index);
            }

            effects.Add((names[j], sum / n * beta[j]));
        }

        (double aic, double bic) = StatInference.InformationCriteria(logLikelihood, k, n);

        return new LimitedDependentResult
        {
            Model = LimitedDependentModel.Probit,
            Coefficients = Coefficient.Table(names, beta, InverseOrUndefined(information, k), double.PositiveInfinity),
            MarginalEffects = effects,
            LogLikelihood = logLikelihood,
            NullLogLikelihood = nullLogLikelihood,
            Aic = aic,
            Bic = bic,
            Fitted = fitted,
            Accuracy = (double)correct / n,
            Observations = n,
            Converged = converged,
            Warnings = NewtonWarnings(information is not null, converged),
        };
    }

    /// <summary>Тобит методом максимального правдоподобия.</summary>
    private static LimitedDependentResult FitTobit(
        Matrix design, Vector y, IReadOnlyList<string> names, double censorPoint)
    {
        int n = design.Height, k = design.Width;

        RegressionResult start = LinearRegression.FitDesign(
            design, y, names, new RegressionOptions { AddIntercept = false }, "начальное приближение");

        var initial = new double[k + 1];
        for (int j = 0; j < k; j++) initial[j] = start.Coefficients[j].Estimate;
        initial[k] = Math.Log(Math.Max(start.Sigma, 1e-6));

        double Negative(double[] parameters) => TobitNegativeLogLikelihood(design, y, censorPoint, parameters);

        // Сам метод Нелдера — Мида, а не переходник: нужен признак сходимости, а не только точка
        AI.Solvers.Optimization.NelderMeadResult search = AI.Solvers.Optimization.NelderMead.Minimize(
            point => Negative(point.ToArray()), new Vector(initial),
            new AI.Solvers.Optimization.NelderMeadOptions { Step = 0.25, MaxIterations = 4000, Tolerance = 1e-10 });
        double[] estimate = search.Point.ToArray();
        double sigmaHat = Math.Exp(Math.Clamp(estimate[k], -20, 20));

        var beta = new double[k];
        for (int j = 0; j < k; j++) beta[j] = estimate[j];

        Matrix covariance = NumericalCovariance(Negative, estimate, k);

        // Расчётные значения — ожидание наблюдаемого (цензурированного) отклика:
        // E[y|x] = c·Φ((c − xb)/σ) + Φ((xb − c)/σ)·xb + σ·φ((xb − c)/σ). Прежде бралось Φ(xb/σ)·xb без σ·φ
        // и без точки цензурирования: на стенде среднее 0,757 вместо 1,097
        var fitted = new Vector(n);
        int censored = 0;
        double uncensoredShare = 0;

        for (int i = 0; i < n; i++)
        {
            double index = 0;
            for (int j = 0; j < k; j++) index += design[i, j] * beta[j];

            double standardized = (index - censorPoint) / sigmaHat;
            double above = EconMath.NormalCdf(standardized);
            fitted[i] = (censorPoint * (1 - above)) + (above * index) + (sigmaHat * EconMath.NormalPdf(standardized));
            uncensoredShare += above;

            if (y[i] <= censorPoint + 1e-12) censored++;
        }

        // Средний предельный эффект на наблюдаемый отклик: Φ((xb − c)/σ)·β
        var effects = new List<(string, double)>();
        for (int j = 1; j < k; j++) effects.Add((names[j], uncensoredShare / n * beta[j]));

        double logLikelihood = -Negative(estimate);

        // Параметров k + 1: коэффициенты и σ
        (double aic, double bic) = StatInference.InformationCriteria(logLikelihood, k + 1, n);

        var warnings = new List<string>();
        if (!search.Converged)
        {
            warnings.Add($"Поиск максимума правдоподобия (Нелдер — Мид) не сошёлся за {search.Iterations} итераций: " +
                "оценки приближённые.");
        }

        if (double.IsNaN(covariance[0, 0]))
        {
            warnings.Add("Гессиан правдоподобия в найденной точке не положительно определён: стандартные ошибки, z и p " +
                "не определены (NaN). Обычно причина — максимум не найден или параметры не идентифицированы.");
        }

        return new LimitedDependentResult
        {
            Model = LimitedDependentModel.Tobit,
            Coefficients = Coefficient.Table(names, beta, covariance, double.PositiveInfinity),
            MarginalEffects = effects,
            LogLikelihood = logLikelihood,
            NullLogLikelihood = TobitNullLogLikelihood(y, censorPoint),
            Aic = aic,
            Bic = bic,
            Fitted = fitted,
            ScaleParameter = sigmaHat,
            CensoredShare = (double)censored / n,
            Observations = n,
            Converged = search.Converged,
            Warnings = warnings,
        };
    }

    /// <summary>Минус логарифм правдоподобия тобита; последний параметр — ln σ.</summary>
    private static double TobitNegativeLogLikelihood(Matrix design, Vector y, double censorPoint, double[] parameters)
    {
        int n = design.Height, k = design.Width;
        double sigma = Math.Exp(Math.Clamp(parameters[k], -20, 20));
        double total = 0;

        for (int i = 0; i < n; i++)
        {
            double index = 0;
            for (int j = 0; j < k; j++) index += design[i, j] * parameters[j];

            if (y[i] <= censorPoint + 1e-12)
            {
                double probability = Math.Clamp(EconMath.NormalCdf((censorPoint - index) / sigma), 1e-300, 1);
                total += Math.Log(probability);
            }
            else
            {
                double standardized = (y[i] - index) / sigma;
                total += Math.Log(Math.Max(EconMath.NormalPdf(standardized) / sigma, 1e-300));
            }
        }

        return -total;
    }

    /// <summary>
    /// Правдоподобие тобита только со свободным членом — максимум по (μ, σ), как <c>llnull</c> у statsmodels.
    /// </summary>
    /// <remarks>
    /// Прежде вместо него бралось ℓ − R²·n/2 по начальной регрессии МНК — формула без обоснования (на стенде
    /// −449,89 вместо −477,71), и псевдо-R² Макфаддена выходил 0,127 вместо 0,177.
    /// </remarks>
    private static double TobitNullLogLikelihood(Vector y, double censorPoint)
    {
        int n = y.Count;
        var ones = new Matrix(n, 1);
        for (int i = 0; i < n; i++) ones[i, 0] = 1;

        (double mean, double variance, _) = StatUtils.MeanAndVariance(y.ToArray(), skipNaN: false);
        double[] start = [mean, Math.Log(Math.Max(Math.Sqrt(variance), 1e-6))];

        double[] optimum = NelderMead.Minimize(
            parameters => TobitNegativeLogLikelihood(ones, y, censorPoint, parameters), start, maxIter: 4000);

        return -TobitNegativeLogLikelihood(ones, y, censorPoint, optimum);
    }

    /// <summary>Пуассоновская или отрицательная биномиальная регрессия при заданной сверхдисперсии.</summary>
    private static LimitedDependentResult FitCount(
        Matrix design, Vector y, IReadOnlyList<string> names, double alpha)
    {
        int n = design.Height, k = design.Width;

        foreach (double value in y)
            if (value < 0) throw new ArgumentException("Счётный отклик не может быть отрицательным.", nameof(y));

        var beta = new double[k];
        beta[0] = Math.Log(Math.Max(y.Average(), 1e-6));

        bool converged = false;
        Matrix? information = null;

        for (int iteration = 0; iteration < MaxIterations; iteration++)
        {
            var gradient = new double[k];
            var hessian = new Matrix(k, k);

            for (int i = 0; i < n; i++)
            {
                double index = 0;
                for (int j = 0; j < k; j++) index += design[i, j] * beta[j];

                double mu = Math.Exp(Math.Clamp(index, -30, 30));
                double weight = alpha > 0 ? mu / (1 + (alpha * mu)) : mu;
                double score = alpha > 0 ? (y[i] - mu) / (1 + (alpha * mu)) : y[i] - mu;

                for (int a = 0; a < k; a++)
                {
                    gradient[a] += design[i, a] * score;
                    for (int b = 0; b < k; b++) hessian[a, b] += weight * design[i, a] * design[i, b];
                }
            }

            // Информационная матрица XᵀWX симметрична: шаг Ньютона — решение через Холецкого, без гребня
            if (!CholeskyDecomposition.TryDecompose(hessian, out Matrix factor)) break;

            information = factor;
            Vector step = CholeskyDecomposition.SolveFactored(factor, gradient);

            double magnitude = 0;
            for (int j = 0; j < k; j++)
            {
                double bounded = Math.Clamp(step[j], -2, 2);
                beta[j] += bounded;
                magnitude += Math.Abs(bounded);
            }

            if (magnitude < Tolerance) { converged = true; break; }
        }

        var fitted = new Vector(n);
        double logLikelihood = 0;

        for (int i = 0; i < n; i++)
        {
            double index = 0;
            for (int j = 0; j < k; j++) index += design[i, j] * beta[j];

            double mu = Math.Exp(Math.Clamp(index, -30, 30));
            fitted[i] = mu;
            logLikelihood += CountLogLikelihood(y[i], mu, alpha);
        }

        double mean = Math.Max(y.Average(), 1e-9);
        double nullLogLikelihood = y.Sum(value => CountLogLikelihood(value, mean, alpha));

        var effects = new List<(string, double)>();
        double meanMu = fitted.Average();
        for (int j = 1; j < k; j++) effects.Add((names[j], meanMu * beta[j]));

        // У отрицательной биномиальной параметр сверхдисперсии тоже оценён: k + 1 параметров, как в statsmodels
        (double aic, double bic) = StatInference.InformationCriteria(logLikelihood, k + (alpha > 0 ? 1 : 0), n);

        return new LimitedDependentResult
        {
            Model = alpha > 0 ? LimitedDependentModel.NegativeBinomial : LimitedDependentModel.Poisson,
            Coefficients = Coefficient.Table(names, beta, InverseOrUndefined(information, k), double.PositiveInfinity),
            MarginalEffects = effects,
            LogLikelihood = logLikelihood,
            NullLogLikelihood = nullLogLikelihood,
            Aic = aic,
            Bic = bic,
            Fitted = fitted,
            ScaleParameter = alpha,
            Observations = n,
            Converged = converged,
            Warnings = NewtonWarnings(information is not null, converged),
        };
    }

    /// <summary>Отрицательная биномиальная регрессия с оценкой сверхдисперсии по профилю правдоподобия.</summary>
    private static LimitedDependentResult FitNegativeBinomial(
        Matrix design, Vector y, IReadOnlyList<string> names)
    {
        double Profile(double[] parameters)
        {
            double alpha = Math.Exp(Math.Clamp(parameters[0], -12, 5));
            return -FitCount(design, y, names, alpha).LogLikelihood;
        }

        double[] optimum = NelderMead.Minimize(Profile, [Math.Log(0.5)], maxIter: 200);
        double alphaHat = Math.Exp(Math.Clamp(optimum[0], -12, 5));

        // Нулевая модель — свободный член и своя сверхдисперсия (μ̂ = ȳ, α — по профилю), как llnull у statsmodels.
        // Прежде α бралась из полной модели: на стенде −621,44 вместо −614,36
        double mean = Math.Max(y.Average(), 1e-9);
        double NullProfile(double[] parameters)
        {
            double alpha = Math.Exp(Math.Clamp(parameters[0], -12, 5));
            return -y.Sum(value => CountLogLikelihood(value, mean, alpha));
        }

        double[] nullOptimum = NelderMead.Minimize(NullProfile, [optimum[0]], maxIter: 200);

        return FitCount(design, y, names, alphaHat) with { NullLogLikelihood = -NullProfile(nullOptimum) };
    }

    /// <summary>Логарифм правдоподобия одного счётного наблюдения.</summary>
    private static double CountLogLikelihood(double y, double mu, double alpha)
    {
        if (alpha <= 0)
            return (y * Math.Log(Math.Max(mu, 1e-300))) - mu - SpecialFunctions.LogGamma(y + 1);

        double theta = 1 / alpha;

        return SpecialFunctions.LogGamma(y + theta) - SpecialFunctions.LogGamma(theta) - SpecialFunctions.LogGamma(y + 1)
            + (theta * Math.Log(theta / (theta + mu)))
            + (y * Math.Log(Math.Max(mu / (theta + mu), 1e-300)));
    }

    /// <summary>
    /// Предупреждения метода Ньютона (пробит, Пуассон, отрицательная биномиальная): как у логита ядра и VAR —
    /// неопределённые ошибки и отсутствие сходимости видны в результате, а не только в NaN таблицы.
    /// </summary>
    private static IReadOnlyList<string> NewtonWarnings(bool informationInvertible, bool converged)
    {
        var warnings = new List<string>();

        if (!informationInvertible)
        {
            warnings.Add("Информационная матрица необратима: стандартные ошибки, z и p не определены (NaN). " +
                "Обычно причина — линейно зависимые регрессоры или полное разделение выборки.");
        }

        if (!converged)
        {
            warnings.Add($"Метод Ньютона не сошёлся за {MaxIterations} итераций: оценки приближённые.");
        }

        return warnings;
    }

    /// <summary>Ковариационная матрица из численного гессиана; при необратимом гессиане — NaN.</summary>
    private static Matrix NumericalCovariance(Func<double[], double> negativeLogLikelihood, double[] point, int k)
    {
        var hessian = new Matrix(NumericalDifferentiation.Hessian(negativeLogLikelihood, point));

        return CholeskyDecomposition.TryDecompose(hessian, out Matrix factor)
            ? CholeskyDecomposition.InverseFromFactor(factor)
            : Undefined(point.Length);
    }

    /// <summary>
    /// Обратная информационная матрица по множителю Холецкого последнего шага; без множителя — NaN.
    /// </summary>
    /// <remarks>
    /// Прежде вместо неё подставлялась единичная матрица: ошибки выходили ровно единицами и давали
    /// правдоподобные, но выдуманные p-значения. Неопределённые ошибки честнее — как у логита ядра.
    /// </remarks>
    private static Matrix InverseOrUndefined(Matrix? factor, int k) =>
        factor is null ? Undefined(k) : CholeskyDecomposition.InverseFromFactor(factor);

    /// <summary>Матрица из NaN: ковариация не определена.</summary>
    private static Matrix Undefined(int k)
    {
        var matrix = new Matrix(k, k);
        Array.Fill(matrix.Data, double.NaN);
        return matrix;
    }
}
