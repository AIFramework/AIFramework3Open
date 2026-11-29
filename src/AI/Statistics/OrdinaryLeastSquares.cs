#nullable enable
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;
using System.Collections.Generic;

namespace AI.Statistics;

/// <summary>Способ оценки ковариационной матрицы коэффициентов МНК.</summary>
public enum CovarianceKind
{
    /// <summary>Классическая: σ²·(XᵀWX)⁻¹.</summary>
    Classical,

    /// <summary>Уайт без поправки (HC0).</summary>
    Hc0,

    /// <summary>Уайт с поправкой n/(n − k) (HC1).</summary>
    Hc1,

    /// <summary>С поправкой на рычаг 1/(1 − h) (HC2).</summary>
    Hc2,

    /// <summary>С поправкой на рычаг 1/(1 − h)² (HC3).</summary>
    Hc3,

    /// <summary>Ньюи — Уэст (ядро Бартлетта, поправка n/(n − k)).</summary>
    NeweyWest,

    /// <summary>Кластерная: поправка G/(G − 1)·(n − 1)/(n − k).</summary>
    Clustered,
}

/// <summary>Настройки оценивания МНК.</summary>
public sealed record LeastSquaresOptions
{
    /// <summary>Веса наблюдений (взвешенный МНК); <c>null</c> — все веса единичные. Отрицательные веса — отказ.</summary>
    public Vector? Weights { get; init; }

    /// <summary>Способ оценки ковариационной матрицы.</summary>
    public CovarianceKind Covariance { get; init; } = CovarianceKind.Classical;

    /// <summary>Число лагов Ньюи — Уэста; 0 — правило ⌊4·(n/100)^(2/9)⌋.</summary>
    public int Lags { get; init; }

    /// <summary>Номера кластеров наблюдений для кластерной ковариации.</summary>
    public IReadOnlyList<int>? Clusters { get; init; }

    /// <summary>Гребневой штраф на коэффициенты, кроме свободного члена; по умолчанию 0.</summary>
    public double Ridge { get; init; }

    /// <summary>
    /// Число параметров, поглощённых преобразованием данных до регрессии: фиктивные переменные объектов и периодов,
    /// вычтенные внутригрупповым преобразованием. Уменьшает остаточные степени свободы n − r − m, как если бы
    /// регрессия оценивалась с этими фиктивными переменными (LSDV). На кластерную поправку не влияет: эффекты,
    /// вложенные в кластеры, её не меняют (как <c>xtreg, fe vce(cluster)</c>). По умолчанию 0.
    /// </summary>
    public int AbsorbedParameters { get; init; }
}

/// <summary>Результат оценивания МНК.</summary>
public sealed class LeastSquaresFit
{
    /// <summary>Оценки коэффициентов в порядке столбцов матрицы плана.</summary>
    public Vector Coefficients { get; init; } = new(0);

    /// <summary>Стандартные ошибки коэффициентов.</summary>
    public Vector StandardErrors { get; init; } = new(0);

    /// <summary>Таблица коэффициентов: t по Стьюденту с <see cref="DegreesOfFreedom"/> степенями свободы.</summary>
    public IReadOnlyList<CoefficientEstimate> Table { get; init; } = [];

    /// <summary>Ковариационная матрица коэффициентов выбранного вида.</summary>
    public Matrix Covariance { get; init; } = new(0, 0);

    /// <summary>
    /// Ковариация без множителя σ²: (XᵀWX)⁺ (с гребнем — (XᵀWX + λI)⁺). Как <c>normalized_cov_params</c> statsmodels:
    /// нужна там, где ковариации разных оценок сравниваются при общей σ² (тест Хаусмана) и в линейном ОММ.
    /// </summary>
    public Matrix NormalizedCovariance { get; init; } = new(0, 0);

    /// <summary>Вид ковариационной матрицы.</summary>
    public CovarianceKind CovarianceKind { get; init; }

    /// <summary>Остатки y − Xβ (невзвешенные).</summary>
    public Vector Residuals { get; init; } = new(0);

    /// <summary>Расчётные значения Xβ.</summary>
    public Vector Fitted { get; init; } = new(0);

    /// <summary>Взвешенная сумма квадратов остатков.</summary>
    public double ResidualSumOfSquares { get; init; }

    /// <summary>Оценка дисперсии ошибки: RSS/(n − r − m).</summary>
    public double Scale { get; init; }

    /// <summary>Остаточные степени свободы n − r − m, где m — <see cref="LeastSquaresOptions.AbsorbedParameters"/>.</summary>
    public double DegreesOfFreedom { get; init; }

    /// <summary>Число наблюдений.</summary>
    public int Observations { get; init; }

    /// <summary>Число столбцов матрицы плана.</summary>
    public int Parameters { get; init; }

    /// <summary>Ранг матрицы плана; меньше <see cref="Parameters"/> при линейной зависимости столбцов.</summary>
    public int Rank { get; init; }

    /// <summary>Номер столбца-константы (свободного члена) или −1.</summary>
    public int InterceptColumn { get; init; } = -1;

    /// <summary>Коэффициент детерминации: центрированный при свободном члене (по взвешенному среднему), иначе нецентрированный.</summary>
    public double RSquared { get; init; }

    /// <summary>Скорректированный коэффициент детерминации.</summary>
    public double AdjustedRSquared { get; init; }

    /// <summary>F-статистика значимости всех коэффициентов, кроме свободного члена; при робастной ковариации — тест Вальда.</summary>
    public double FStatistic { get; init; }

    /// <summary>p-значение F-статистики.</summary>
    public double FPValue { get; init; }

    /// <summary>Степени свободы модели r − (есть свободный член ? 1 : 0).</summary>
    public int ModelDegreesOfFreedom { get; init; }

    /// <summary>Логарифм гауссова правдоподобия.</summary>
    public double LogLikelihood { get; init; }

    /// <summary>Критерий Акаике −2ℓ + 2(r + m).</summary>
    public double Aic { get; init; }

    /// <summary>Байесовский критерий −2ℓ + (r + m)·ln n.</summary>
    public double Bic { get; init; }

    /// <summary>Число обусловленности матрицы плана (взвешенной) σmax/σmin — как <c>condition_number</c> statsmodels.</summary>
    public double ConditionNumber => _condition.Value;

    // Число обусловленности исходной матрицы требует ещё одного QR-разложения: считается при первом обращении
    internal Lazy<double> _condition = new(() => double.NaN);

    /// <summary>Предупреждения: линейная зависимость регрессоров, сильная мультиколлинеарность.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>
/// Метод наименьших квадратов: обычный, взвешенный, с гребнем; классическая и робастные ковариации.
/// </summary>
/// <remarks>
/// <para>
/// Единственная реализация МНК во фреймворке. Канон выбран сверкой всех прежних копий со statsmodels: все они решали
/// нормальные уравнения и на плохо обусловленных данных теряли до половины цифр, а на данных со сдвигом 10⁸ отказывали.
/// Здесь нормальные уравнения не строятся: матрица плана раскладывается отражениями Хаусхолдера (QR), множитель R —
/// сингулярным разложением, решение — как псевдообратная (наименьшей нормы), то есть при линейно зависимых столбцах
/// ответ тот же, что у <c>statsmodels.OLS</c> (pinv), а зависимость видна в <see cref="LeastSquaresFit.Warnings"/>.
/// </para>
/// <para>
/// Если в матрице плана есть столбец-константа, остальные столбцы центрируются (по взвешенному среднему) — это та же
/// модель в другой параметризации, свободный член восстанавливается точно: β₀ = α − x̄ᵀb. Так данные со сдвигом 10⁸
/// оцениваются без потери точности (statsmodels на них отбрасывает малое сингулярное число и ошибается).
/// </para>
/// <para>
/// p-значения и интервалы — по t(n − r), как в statsmodels для МНК. Взвешенный R² считается от взвешенного среднего.
/// </para>
/// </remarks>
public static class OrdinaryLeastSquares
{
    private const double Epsilon = 2.220446049250313e-16;

    /// <summary>Порог числа обусловленности (после выравнивания столбцов), выше которого выдаётся предупреждение.</summary>
    public const double MulticollinearityThreshold = 1e5;

    /// <summary>
    /// Оценивает регрессию по матрице плана (свободный член — столбец констант, если нужен).
    /// </summary>
    /// <param name="design">Матрица плана n×k.</param>
    /// <param name="response">Отклик длины n.</param>
    /// <param name="options">Настройки; <c>null</c> — обычный МНК с классической ковариацией.</param>
    /// <exception cref="ArgumentException">Размерности не согласованы, веса отрицательны, наблюдений не больше ранга.</exception>
    public static LeastSquaresFit Fit(Matrix design, Vector response, LeastSquaresOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(response);
        options ??= new LeastSquaresOptions();

        int n = design.Height, k = design.Width;

        if (response.Count != n)
            throw new ArgumentException($"Строк матрицы плана {n}, а длина отклика {response.Count}.", nameof(response));
        if (k == 0 || n < k)
            throw new ArgumentException($"Наблюдений ({n}) должно быть не меньше числа параметров ({k}).", nameof(design));
        if (options.AbsorbedParameters < 0)
            throw new ArgumentException($"Поглощённых параметров {options.AbsorbedParameters}: число не может быть отрицательным.", nameof(options));

        var weights = new double[n];
        for (int i = 0; i < n; i++)
        {
            double w = options.Weights is null ? 1 : options.Weights[i];
            if (!(w >= 0) || double.IsPositiveInfinity(w))
                throw new ArgumentException($"Вес наблюдения {i} равен {w}: веса должны быть неотрицательными числами.", nameof(options));
            weights[i] = w;
        }

        if (options.Weights is not null && options.Weights.Count != n)
            throw new ArgumentException($"Весов {options.Weights.Count}, а наблюдений {n}.", nameof(options));

        int intercept = FindIntercept(design);
        double weightSum = 0;
        for (int i = 0; i < n; i++) weightSum += weights[i];

        // Средние столбцов (кроме константы): в центрированной параметризации столбцы ортогональны константе
        var means = new double[k];
        if (intercept >= 0 && weightSum > 0)
        {
            for (int j = 0; j < k; j++)
            {
                if (j == intercept) continue;
                double sum = 0;
                for (int i = 0; i < n; i++) sum += weights[i] * design.Data[(i * k) + j];
                means[j] = sum / weightSum;
            }
        }

        bool ridge = options.Ridge > 0;
        int ridgeRows = ridge ? k - (intercept >= 0 ? 1 : 0) : 0;
        int m = n + ridgeRows;

        // Z — взвешенная центрированная матрица плана (плюс строки гребня), zy — взвешенный отклик
        var z = new double[m * k];
        var zy = new double[m];
        var rootWeights = new double[n];

        for (int i = 0; i < n; i++)
        {
            double sw = Math.Sqrt(weights[i]);
            rootWeights[i] = sw;
            for (int j = 0; j < k; j++) z[(i * k) + j] = sw * (design.Data[(i * k) + j] - means[j]);
            zy[i] = sw * response[i];
        }

        if (ridge)
        {
            double root = Math.Sqrt(options.Ridge);
            int row = n;
            for (int j = 0; j < k; j++)
            {
                if (j == intercept) continue;
                z[(row * k) + j] = root;
                row++;
            }
        }

        var columnNorms = new double[k];
        for (int j = 0; j < k; j++)
        {
            double sum = 0;
            for (int i = 0; i < n; i++) sum += z[(i * k) + j] * z[(i * k) + j];
            columnNorms[j] = Math.Sqrt(sum);
        }

        // Отражения портят массив на месте, а строки Z ещё нужны робастной ковариации
        Matrix r = HouseholderTriangularize((double[])z.Clone(), zy, m, k);
        (Matrix u, double[] sigma, Matrix v) = SingularValueDecomposition.Decompose(r);

        double tolerance = sigma[0] * Math.Max(n, k) * Epsilon;
        int rank = 0;
        while (rank < k && sigma[rank] > tolerance) rank++;

        // n = r — точная подгонка (как statsmodels: оценки есть, σ² и ошибки не определены — NaN и предупреждение)

        // β_z = V·Σ⁺·Uᵀ·(Qᵀy), (ZᵀZ)⁺ = V·Σ⁺²·Vᵀ
        var betaZ = new double[k];
        var pseudo = new Matrix(k, k);
        for (int s = 0; s < rank; s++)
        {
            double projection = 0;
            for (int i = 0; i < k; i++) projection += u[i, s] * zy[i];
            projection /= sigma[s];

            double inverseSquare = 1 / (sigma[s] * sigma[s]);
            for (int a = 0; a < k; a++)
            {
                betaZ[a] += v[a, s] * projection;
                for (int b = 0; b < k; b++) pseudo.Data[(a * k) + b] += v[a, s] * v[b, s] * inverseSquare;
            }
        }

        var fitted = new Vector(n);
        var residuals = new Vector(n);
        double rss = 0;
        for (int i = 0; i < n; i++)
        {
            double prediction = 0;
            for (int j = 0; j < k; j++) prediction += (design.Data[(i * k) + j] - means[j]) * betaZ[j];
            fitted[i] = prediction;
            residuals[i] = response[i] - prediction;
            rss += weights[i] * residuals[i] * residuals[i];
        }

        int absorbed = options.AbsorbedParameters;
        double df = n - rank - absorbed;
        if (df < 0)
        {
            throw new ArgumentException(
                $"Наблюдений ({n}) меньше, чем параметров вместе с поглощёнными ({rank} + {absorbed}).", nameof(options));
        }

        double scale = df > 0 ? rss / df : double.NaN;
        Matrix covarianceZ = CovarianceOf(z, residuals, rootWeights, pseudo, scale, n, k, df, n - rank, options);

        // Переход к исходной параметризации: β₀ = α − Σ b_j·x̄_j / c, где c — значение константы
        var transform = Matrix.Identity(k);
        if (intercept >= 0)
        {
            double constant = design.Data[intercept];
            for (int j = 0; j < k; j++)
                if (j != intercept) transform.Data[(intercept * k) + j] = -means[j] / constant;
        }

        Vector beta = transform.MulMatrOnVectColumn(new Vector(betaZ));
        Matrix covariance = transform * covarianceZ * transform.Transpose();
        Matrix normalized = transform * pseudo * transform.Transpose();
        var errors = new Vector(k);
        for (int j = 0; j < k; j++) errors[j] = Math.Sqrt(covariance[j, j]);

        double tss = 0;
        double weightedMean = 0;
        if (intercept >= 0 && weightSum > 0)
        {
            for (int i = 0; i < n; i++) weightedMean += weights[i] * response[i];
            weightedMean /= weightSum;
        }

        for (int i = 0; i < n; i++)
        {
            double deviation = response[i] - weightedMean;
            tss += weights[i] * deviation * deviation;
        }

        int hasIntercept = intercept >= 0 ? 1 : 0;
        double rSquared = tss > 0 ? 1 - (rss / tss) : double.NaN;
        double adjusted = 1 - ((n - hasIntercept) / df * (1 - rSquared));
        int modelDf = rank - hasIntercept;

        (double fStatistic, double fPValue) = FTest(beta, covariance, rSquared, intercept, modelDf, df, options.Covariance);

        double logLikelihood = (-0.5 * n * (Math.Log(2 * Math.PI) + Math.Log(rss / n) + 1));
        if (options.Weights is not null)
            for (int i = 0; i < n; i++) logLikelihood += 0.5 * Math.Log(weights[i]);

        var warnings = new List<string>();
        if (df == 0)
        {
            warnings.Add($"Наблюдений ({n}) столько же, сколько оцениваемых параметров: подгонка точная, остатков нет, " +
                "стандартные ошибки, p-значения и F не определены.");
        }

        if (rank < k)
        {
            warnings.Add($"Регрессоры линейно зависимы: ранг матрицы плана {rank} из {k}. Коэффициенты по отдельности не " +
                "идентифицированы; показано решение наименьшей нормы (как псевдообратная в statsmodels).");
        }
        else
        {
            double equilibrated = EquilibratedCondition(r, columnNorms);
            if (equilibrated > MulticollinearityThreshold)
            {
                warnings.Add($"Сильная мультиколлинеарность: число обусловленности регрессоров {equilibrated:G3} " +
                    $"(после приведения столбцов к единичной длине); оценки неустойчивы, теряется до {Math.Log10(equilibrated):F0} значащих цифр.");
            }
        }

        return new LeastSquaresFit
        {
            Coefficients = beta,
            StandardErrors = errors,
            Table = CoefficientEstimate.Table(beta.ToArray(), errors.ToArray(), df),
            Covariance = covariance,
            NormalizedCovariance = normalized,
            CovarianceKind = options.Covariance,
            Residuals = residuals,
            Fitted = fitted,
            ResidualSumOfSquares = rss,
            Scale = scale,
            DegreesOfFreedom = df,
            Observations = n,
            Parameters = k,
            Rank = rank,
            InterceptColumn = intercept,
            RSquared = rSquared,
            AdjustedRSquared = adjusted,
            FStatistic = fStatistic,
            FPValue = fPValue,
            ModelDegreesOfFreedom = modelDf,
            LogLikelihood = logLikelihood,
            Aic = (-2 * logLikelihood) + (2 * (rank + absorbed)),
            Bic = (-2 * logLikelihood) + ((rank + absorbed) * Math.Log(n)),
            _condition = intercept >= 0
                ? new Lazy<double>(() => RawCondition(design, rootWeights))
                : new Lazy<double>(sigma[0] / sigma[k - 1]),
            Warnings = warnings,
        };
    }

    /// <summary>Первый столбец, все элементы которого равны одному ненулевому числу.</summary>
    private static int FindIntercept(Matrix design)
    {
        int n = design.Height, k = design.Width;

        for (int j = 0; j < k; j++)
        {
            double first = design.Data[j];
            if (first == 0 || !double.IsFinite(first)) continue;

            bool constant = true;
            for (int i = 1; i < n && constant; i++) constant = design.Data[(i * k) + j] == first;
            if (constant) return j;
        }

        return -1;
    }

    /// <summary>
    /// Отражения Хаусхолдера на месте: возвращает R (k×k), правая часть <paramref name="rhs"/> заменяется на Qᵀ·rhs.
    /// </summary>
    private static Matrix HouseholderTriangularize(double[] a, double[] rhs, int m, int k)
    {
        var column = new double[m];

        for (int j = 0; j < k; j++)
        {
            double norm = 0;
            for (int i = j; i < m; i++) norm += a[(i * k) + j] * a[(i * k) + j];
            norm = Math.Sqrt(norm);
            if (norm == 0) continue;

            double head = a[(j * k) + j];
            double alpha = head > 0 ? -norm : norm;

            // v = x − α·e₁, нормировка vᵀv/2 = α² − α·x₁
            for (int i = j; i < m; i++) column[i] = a[(i * k) + j];
            column[j] -= alpha;
            double beta = (alpha * alpha) - (alpha * head);

            for (int c = j; c < k; c++)
            {
                double dot = 0;
                for (int i = j; i < m; i++) dot += column[i] * a[(i * k) + c];
                double factor = dot / beta;
                for (int i = j; i < m; i++) a[(i * k) + c] -= factor * column[i];
            }

            double dotRhs = 0;
            for (int i = j; i < m; i++) dotRhs += column[i] * rhs[i];
            double factorRhs = dotRhs / beta;
            for (int i = j; i < m; i++) rhs[i] -= factorRhs * column[i];
        }

        var r = new Matrix(k, k);
        for (int i = 0; i < k; i++)
            for (int j = i; j < k; j++) r.Data[(i * k) + j] = a[(i * k) + j];

        return r;
    }

    /// <summary>
    /// Ковариация коэффициентов в центрированной параметризации: классическая или сэндвич P·M·P. <paramref name="df"/> —
    /// остаточные степени свободы с поглощёнными параметрами, <paramref name="clusterDf"/> — без них (кластерная поправка).
    /// </summary>
    private static Matrix CovarianceOf(
        double[] z, Vector residuals, double[] rootWeights, Matrix pseudo, double scale, int n, int k, double df,
        double clusterDf, LeastSquaresOptions options)
    {
        if (options.Covariance == CovarianceKind.Classical)
            return pseudo * scale;

        var meat = new Matrix(k, k);
        double[] mt = meat.Data;
        var u = new double[n];
        for (int i = 0; i < n; i++) u[i] = rootWeights[i] * residuals[i];

        void AddOuter(ReadOnlySpan<double> left, ReadOnlySpan<double> right, double factor)
        {
            for (int a = 0; a < k; a++)
            {
                double la = factor * left[a];
                for (int b = 0; b < k; b++) mt[(a * k) + b] += la * right[b];
            }
        }

        switch (options.Covariance)
        {
            case CovarianceKind.Clustered:
            {
                IReadOnlyList<int> clusters = options.Clusters
                    ?? throw new ArgumentException("Для кластерной ковариации нужны номера кластеров.", nameof(options));
                if (clusters.Count != n)
                    throw new ArgumentException($"Номеров кластеров {clusters.Count}, а наблюдений {n}.", nameof(options));

                var groups = new Dictionary<int, double[]>();
                for (int i = 0; i < n; i++)
                {
                    if (!groups.TryGetValue(clusters[i], out double[]? sum)) groups[clusters[i]] = sum = new double[k];
                    for (int j = 0; j < k; j++) sum[j] += u[i] * z[(i * k) + j];
                }

                foreach (double[] sum in groups.Values) AddOuter(sum, sum, 1);

                int g = groups.Count;
                double correction = g > 1 ? (double)g / (g - 1) * (n - 1) / clusterDf : 1;
                for (int i = 0; i < mt.Length; i++) mt[i] *= correction;
                break;
            }

            case CovarianceKind.NeweyWest:
            {
                for (int i = 0; i < n; i++)
                {
                    ReadOnlySpan<double> row = z.AsSpan(i * k, k);
                    AddOuter(row, row, u[i] * u[i]);
                }

                int lags = options.Lags > 0 ? options.Lags : Math.Max(1, (int)Math.Floor(4 * Math.Pow(n / 100.0, 2.0 / 9.0)));
                for (int l = 1; l <= lags && l < n; l++)
                {
                    double bartlett = 1.0 - ((double)l / (lags + 1));
                    for (int t = l; t < n; t++)
                    {
                        ReadOnlySpan<double> current = z.AsSpan(t * k, k), lagged = z.AsSpan((t - l) * k, k);
                        double factor = bartlett * u[t] * u[t - l];
                        AddOuter(current, lagged, factor);
                        AddOuter(lagged, current, factor);
                    }
                }

                double correction = n / df;
                for (int i = 0; i < mt.Length; i++) mt[i] *= correction;
                break;
            }

            default:
            {
                for (int i = 0; i < n; i++)
                {
                    ReadOnlySpan<double> row = z.AsSpan(i * k, k);
                    double squared = u[i] * u[i];

                    if (options.Covariance is CovarianceKind.Hc2 or CovarianceKind.Hc3)
                    {
                        double leverage = pseudo.QuadraticForm(new Vector(row.ToArray()));
                        squared = options.Covariance == CovarianceKind.Hc2
                            ? squared / (1 - leverage)
                            : squared / ((1 - leverage) * (1 - leverage));
                    }

                    AddOuter(row, row, squared);
                }

                if (options.Covariance == CovarianceKind.Hc1)
                {
                    double correction = n / df;
                    for (int i = 0; i < mt.Length; i++) mt[i] *= correction;
                }

                break;
            }
        }

        return pseudo * meat * pseudo;
    }

    /// <summary>F-статистика: классическая через R² или тест Вальда по робастной ковариации.</summary>
    private static (double F, double P) FTest(
        Vector beta, Matrix covariance, double rSquared, int intercept, int modelDf, double df, CovarianceKind kind)
    {
        if (modelDf <= 0)
            return (double.NaN, double.NaN);

        double f;
        if (kind == CovarianceKind.Classical)
        {
            f = rSquared / modelDf / ((1 - rSquared) / df);
        }
        else
        {
            int k = beta.Count, q = intercept >= 0 ? k - 1 : k;
            var slopes = new Vector(q);
            var block = new Matrix(q, q);
            for (int a = 0, ia = 0; a < k; a++)
            {
                if (a == intercept) continue;
                slopes[ia] = beta[a];
                for (int b = 0, ib = 0; b < k; b++)
                {
                    if (b == intercept) continue;
                    block[ia, ib++] = covariance[a, b];
                }
                ia++;
            }

            // Вальд: bᵀ·V⁺·b / q (псевдообратная — на случай неполного ранга)
            (Matrix u, double[] sigma, Matrix v) = SingularValueDecomposition.Decompose(block);
            double tolerance = sigma[0] * q * Epsilon, wald = 0;
            for (int s = 0; s < q; s++)
            {
                if (sigma[s] <= tolerance) continue;
                double left = 0, right = 0;
                for (int i = 0; i < q; i++) { left += u[i, s] * slopes[i]; right += v[i, s] * slopes[i]; }
                wald += left * right / sigma[s];
            }

            f = wald / modelDf;
        }

        return (f, StatInference.FSf(f, modelDf, df));
    }

    /// <summary>Число обусловленности после приведения столбцов к единичной норме (не зависит от единиц измерения).</summary>
    private static double EquilibratedCondition(Matrix r, double[] columnNorms)
    {
        int k = r.Width;
        var scaled = new Matrix(k, k);
        for (int i = 0; i < k; i++)
            for (int j = 0; j < k; j++) scaled[i, j] = columnNorms[j] > 0 ? r[i, j] / columnNorms[j] : 0;

        double[] sigma = SingularValueDecomposition.Decompose(scaled).sigma;
        return sigma[0] / sigma[k - 1];
    }

    /// <summary>Число обусловленности исходной (нецентрированной) взвешенной матрицы плана, как в statsmodels.</summary>
    private static double RawCondition(Matrix design, double[] rootWeights)
    {
        int n = design.Height, k = design.Width;
        var a = new double[n * k];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < k; j++) a[(i * k) + j] = rootWeights[i] * design.Data[(i * k) + j];

        Matrix r = HouseholderTriangularize(a, new double[n], n, k);
        double[] sigma = SingularValueDecomposition.Decompose(r).sigma;
        return sigma[0] / sigma[k - 1];
    }
}
