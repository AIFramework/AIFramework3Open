#nullable enable
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;
using System.Collections.Generic;
using System.Linq;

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
    /// Штрафовать коэффициенты гребня в стандартизованных единицах: штраф λ·Σ(s_j·b_j)², s_j — (взвешенное) СКО
    /// столбца. Тогда сила гребня не зависит от масштаба регрессоров (как гребень после StandardScaler в sklearn).
    /// По умолчанию <c>false</c> — штраф λ·Σb_j².
    /// </summary>
    public bool StandardizedRidge { get; init; }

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
    /// <remarks>
    /// Считается при первом обращении: p-значения и квантили Стьюдента — самая дорогая часть результата, а системам
    /// уравнений (VAR, Гренджер, вспомогательные регрессии Йохансена) нужны только оценки и остатки.
    /// </remarks>
    public IReadOnlyList<CoefficientEstimate> Table
    {
        get => _table ??= _tableFactory?.Invoke() ?? [];
        init => _table = value;
    }

    private IReadOnlyList<CoefficientEstimate>? _table;

    // Отложенное построение таблицы (чистая функция оценок и ошибок: повторный расчёт при гонке безвреден)
    internal Func<IReadOnlyList<CoefficientEstimate>>? _tableFactory;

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

/// <summary>Сила гребня, выбранная обобщённой перекрёстной проверкой.</summary>
/// <param name="Ridge">Выбранная сила λ (в единицах <see cref="LeastSquaresOptions.Ridge"/>).</param>
/// <param name="Score">Значение GCV при выбранной силе: n·RSS/(n − df)².</param>
/// <param name="EffectiveParameters">Эффективное число параметров df = tr(H) при выбранной силе.</param>
/// <param name="OnBoundary">Выбрана крайняя точка сетки: минимум может лежать за её пределами.</param>
public sealed record RidgeSelection(double Ridge, double Score, double EffectiveParameters, bool OnBoundary);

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
        ArgumentNullException.ThrowIfNull(response);
        return FitMany(design, [response], options)[0];
    }

    /// <summary>
    /// Оценивает регрессии нескольких откликов на одну и ту же матрицу плана: одно разложение на все уравнения.
    /// </summary>
    /// <remarks>
    /// Матрица плана раскладывается (QR и SVD множителя R) один раз, отражения применяются ко всем откликам сразу.
    /// Так оцениваются системы с общими регрессорами — уравнения VAR, полные и ограниченные регрессии теста
    /// Гренджера, вспомогательные регрессии Йохансена. Результат по каждому отклику тот же, что у
    /// <see cref="Fit"/> по отдельности, до последнего бита: арифметика по каждому отклику та же.
    /// </remarks>
    /// <param name="design">Матрица плана n×k.</param>
    /// <param name="responses">Отклики длины n.</param>
    /// <param name="options">Настройки, общие для всех уравнений.</param>
    /// <returns>Результаты в порядке откликов.</returns>
    /// <exception cref="ArgumentException">Размерности не согласованы, веса отрицательны, наблюдений не больше ранга.</exception>
    public static IReadOnlyList<LeastSquaresFit> FitMany(
        Matrix design, IReadOnlyList<Vector> responses, LeastSquaresOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(responses);
        options ??= new LeastSquaresOptions();

        int n = design.Height, k = design.Width;

        foreach (Vector response in responses)
        {
            ArgumentNullException.ThrowIfNull(response, nameof(responses));
            if (response.Count != n)
                throw new ArgumentException($"Строк матрицы плана {n}, а длина отклика {response.Count}.", nameof(responses));
        }

        if (k == 0 || n < k)
            throw new ArgumentException($"Наблюдений ({n}) должно быть не меньше числа параметров ({k}).", nameof(design));
        if (options.AbsorbedParameters < 0)
            throw new ArgumentException($"Поглощённых параметров {options.AbsorbedParameters}: число не может быть отрицательным.", nameof(options));

        Prepared prepared = Prepare(design, options);
        int m = prepared.Rows;

        // Отклики во взвешенном виде (строки гребня — нули); отражения превратят их в Qᵀy
        var transformed = new double[responses.Count][];
        for (int r = 0; r < responses.Count; r++)
        {
            var zy = new double[m];
            for (int i = 0; i < n; i++) zy[i] = prepared.RootWeights[i] * responses[r][i];
            transformed[r] = zy;
        }

        // Отражения портят массив на месте, а строки Z ещё нужны робастной ковариации
        Matrix factor = HouseholderTriangularize((double[])prepared.Z.Clone(), transformed, m, k);
        (Matrix u, double[] sigma, Matrix v) = SingularValueDecomposition.Decompose(factor);

        double tolerance = sigma[0] * Math.Max(n, k) * Epsilon;
        int rank = 0;
        while (rank < k && sigma[rank] > tolerance) rank++;

        // (ZᵀZ)⁺ = V·Σ⁺²·Vᵀ — общая для всех уравнений
        var pseudo = new Matrix(k, k);
        for (int s = 0; s < rank; s++)
        {
            double inverseSquare = 1 / (sigma[s] * sigma[s]);
            for (int a = 0; a < k; a++)
                for (int b = 0; b < k; b++) pseudo.Data[(a * k) + b] += v[a, s] * v[b, s] * inverseSquare;
        }

        // Переход к исходной параметризации: β₀ = α − Σ b_j·x̄_j / c, где c — значение константы
        var transform = Matrix.Identity(k);
        if (prepared.Intercept >= 0)
        {
            double constant = design.Data[prepared.Intercept];
            for (int j = 0; j < k; j++)
                if (j != prepared.Intercept) transform.Data[(prepared.Intercept * k) + j] = -prepared.Means[j] / constant;
        }

        Matrix normalized = transform * pseudo * transform.Transpose();
        IReadOnlyList<string> warnings = DesignWarnings(n, k, rank, options.AbsorbedParameters, factor, prepared.ColumnNorms);
        double[] rootWeights = prepared.RootWeights;
        var condition = prepared.Intercept >= 0
            ? new Lazy<double>(() => RawCondition(design, rootWeights))
            : new Lazy<double>(sigma[0] / sigma[k - 1]);

        var fits = new LeastSquaresFit[responses.Count];
        for (int r = 0; r < responses.Count; r++)
        {
            fits[r] = Solve(
                design, responses[r], transformed[r], prepared, options, u, sigma, v, rank, pseudo, transform, normalized,
                warnings, condition);
        }

        return fits;
    }

    /// <summary>
    /// Выбирает силу гребня обобщённой перекрёстной проверкой (GCV) в закрытой форме, как <c>RidgeCV</c> в sklearn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// GCV(λ) = n·RSS(λ)/(n − df(λ))², df(λ) = tr H(λ) — приближение ошибки перекрёстной проверки с исключением по
    /// одному. Матрица плана раскладывается один раз (QR и SVD), после чего для каждой λ и RSS, и df считаются через
    /// сингулярные числа: f_i = s_i²/(s_i² + λ), df = [свободный член] + Σf_i, RSS = ‖y_c‖² − Σ(uᵢᵀy)²(2f_i − f_i²).
    /// </para>
    /// <para>
    /// Свободный член не штрафуется. Штраф — по <see cref="LeastSquaresOptions.StandardizedRidge"/>: в стандартизованных
    /// единицах сетка по умолчанию λ = W·10^e, e = −6 … 2 с шагом ¼ (W — сумма весов, то есть n), то есть относительно
    /// дисперсии регрессоров; без стандартизации — та же сетка, умноженная на средний квадрат СКО столбцов.
    /// </para>
    /// </remarks>
    /// <param name="design">Матрица плана n×k.</param>
    /// <param name="response">Отклик.</param>
    /// <param name="options">Веса и вид штрафа; собственное значение <see cref="LeastSquaresOptions.Ridge"/> не используется.</param>
    /// <param name="candidates">Сетка значений λ; <c>null</c> — сетка по умолчанию.</param>
    /// <returns>Выбранная сила, значение GCV, эффективное число параметров, признак края сетки.</returns>
    /// <exception cref="ArgumentException">Размерности не согласованы или сетка пуста.</exception>
    public static RidgeSelection SelectRidge(
        Matrix design, Vector response, LeastSquaresOptions? options = null, IReadOnlyList<double>? candidates = null)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(response);
        options ??= new LeastSquaresOptions();

        int n = design.Height, k = design.Width;
        if (response.Count != n)
            throw new ArgumentException($"Строк матрицы плана {n}, а длина отклика {response.Count}.", nameof(response));
        if (k == 0 || n < k)
            throw new ArgumentException($"Наблюдений ({n}) должно быть не меньше числа параметров ({k}).", nameof(design));

        Prepared prepared = Prepare(design, options with { Ridge = 0 });
        int intercept = prepared.Intercept;

        // Штрафуемые столбцы — все, кроме свободного члена; в стандартизованных единицах — делённые на СКО
        var penalized = new List<int>();
        var scales = new List<double>();
        double meanSquare = 0;
        for (int j = 0; j < k; j++)
        {
            if (j == intercept) continue;

            double std = prepared.WeightSum > 0 ? prepared.ColumnNorms[j] / Math.Sqrt(prepared.WeightSum) : 0;
            if (!(std > 0)) continue;

            penalized.Add(j);
            scales.Add(options.StandardizedRidge ? std : 1);
            meanSquare += std * std;
        }

        int q = penalized.Count, hasIntercept = intercept >= 0 ? 1 : 0;
        if (q > 0) meanSquare /= q;

        double baseline = prepared.WeightSum * (options.StandardizedRidge ? 1 : Math.Max(meanSquare, Epsilon));
        IReadOnlyList<double> grid = candidates ?? [.. Enumerable.Range(0, 33).Select(e => baseline * Math.Pow(10, -6 + (e * 0.25)))];
        if (grid.Count == 0) throw new ArgumentException("Сетка значений гребня пуста.", nameof(candidates));

        // Центрированный (при свободном члене) взвешенный отклик и его квадрат нормы
        double mean = 0;
        if (intercept >= 0 && prepared.WeightSum > 0)
        {
            for (int i = 0; i < n; i++) mean += prepared.Weights[i] * response[i];
            mean /= prepared.WeightSum;
        }

        var yc = new double[n];
        double total = 0;
        for (int i = 0; i < n; i++)
        {
            yc[i] = prepared.RootWeights[i] * (response[i] - mean);
            total += yc[i] * yc[i];
        }

        var singular = new double[0];
        var projections = new double[0];
        if (q > 0)
        {
            var zs = new double[n * q];
            for (int i = 0; i < n; i++)
                for (int c = 0; c < q; c++) zs[(i * q) + c] = prepared.Z[(i * k) + penalized[c]] / scales[c];

            var qty = (double[])yc.Clone();
            Matrix factor = HouseholderTriangularize(zs, [qty], n, q);
            (Matrix u, double[] sigma, _) = SingularValueDecomposition.Decompose(factor);

            singular = sigma;
            projections = new double[q];
            for (int s = 0; s < q; s++)
            {
                double p = 0;
                for (int l = 0; l < q; l++) p += u[l, s] * qty[l];
                projections[s] = p;
            }
        }

        double bestRidge = double.NaN, bestScore = double.PositiveInfinity, bestDf = double.NaN;
        int bestIndex = -1;

        for (int index = 0; index < grid.Count; index++)
        {
            double lambda = grid[index];
            if (!(lambda >= 0)) throw new ArgumentException($"Сила гребня {lambda}: значения сетки должны быть неотрицательными.", nameof(candidates));

            double df = hasIntercept, rss = total;
            for (int s = 0; s < singular.Length; s++)
            {
                double s2 = singular[s] * singular[s];
                double f = s2 + lambda > 0 ? s2 / (s2 + lambda) : 0;
                df += f;
                rss -= projections[s] * projections[s] * ((2 * f) - (f * f));
            }

            double score = n - df > 0 ? n * Math.Max(rss, 0) / ((n - df) * (n - df)) : double.PositiveInfinity;
            if (score < bestScore)
            {
                bestScore = score;
                bestRidge = lambda;
                bestDf = df;
                bestIndex = index;
            }
        }

        return new RidgeSelection(bestRidge, bestScore, bestDf, candidates is null && (bestIndex == 0 || bestIndex == grid.Count - 1));
    }

    /// <summary>Общая часть оценивания: веса, центрирование, взвешенная матрица плана со строками гребня.</summary>
    private sealed record Prepared(
        double[] Weights, double[] RootWeights, double WeightSum, int Intercept, double[] Means, double[] Z,
        double[] ColumnNorms, int Rows);

    /// <summary>Веса, свободный член, центрирование и взвешенная матрица Z (плюс строки гребня).</summary>
    private static Prepared Prepare(Matrix design, LeastSquaresOptions options)
    {
        int n = design.Height, k = design.Width;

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

        var z = new double[m * k];
        var rootWeights = new double[n];

        for (int i = 0; i < n; i++)
        {
            double sw = Math.Sqrt(weights[i]);
            rootWeights[i] = sw;
            for (int j = 0; j < k; j++) z[(i * k) + j] = sw * (design.Data[(i * k) + j] - means[j]);
        }

        var columnNorms = new double[k];
        for (int j = 0; j < k; j++)
        {
            double sum = 0;
            for (int i = 0; i < n; i++) sum += z[(i * k) + j] * z[(i * k) + j];
            columnNorms[j] = Math.Sqrt(sum);
        }

        if (ridge)
        {
            double root = Math.Sqrt(options.Ridge);
            int row = n;
            for (int j = 0; j < k; j++)
            {
                if (j == intercept) continue;

                // В стандартизованных единицах штраф λ·(s_j·b_j)²: строка гребня умножается на СКО столбца
                double scale = options.StandardizedRidge
                    ? (weightSum > 0 ? columnNorms[j] / Math.Sqrt(weightSum) : 0)
                    : 1;
                z[(row * k) + j] = root * scale;
                row++;
            }
        }

        return new Prepared(weights, rootWeights, weightSum, intercept, means, z, columnNorms, m);
    }

    /// <summary>Предупреждения о матрице плана — общие для всех уравнений с ней.</summary>
    private static IReadOnlyList<string> DesignWarnings(
        int n, int k, int rank, int absorbed, Matrix factor, double[] columnNorms)
    {
        var warnings = new List<string>();
        if (n - rank - absorbed == 0)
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
            double equilibrated = EquilibratedCondition(factor, columnNorms);
            if (equilibrated > MulticollinearityThreshold)
            {
                warnings.Add($"Сильная мультиколлинеарность: число обусловленности регрессоров {equilibrated:G3} " +
                    $"(после приведения столбцов к единичной длине); оценки неустойчивы, теряется до {Math.Log10(equilibrated):F0} значащих цифр.");
            }
        }

        return warnings;
    }

    /// <summary>Поуравненная часть: оценки, остатки, ковариация, критерии одного отклика.</summary>
    private static LeastSquaresFit Solve(
        Matrix design, Vector response, double[] zy, Prepared prepared, LeastSquaresOptions options,
        Matrix u, double[] sigma, Matrix v, int rank, Matrix pseudo, Matrix transform, Matrix normalized,
        IReadOnlyList<string> warnings, Lazy<double> condition)
    {
        int n = design.Height, k = design.Width;
        int intercept = prepared.Intercept;
        double[] weights = prepared.Weights, means = prepared.Means;

        // n = r — точная подгонка (как statsmodels: оценки есть, σ² и ошибки не определены — NaN и предупреждение)

        // β_z = V·Σ⁺·Uᵀ·(Qᵀy)
        var betaZ = new double[k];
        for (int s = 0; s < rank; s++)
        {
            double projection = 0;
            for (int i = 0; i < k; i++) projection += u[i, s] * zy[i];
            projection /= sigma[s];

            for (int a = 0; a < k; a++) betaZ[a] += v[a, s] * projection;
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
        Matrix covarianceZ = CovarianceOf(prepared.Z, residuals, prepared.RootWeights, pseudo, scale, n, k, df, n - rank, options);

        Vector beta = transform.MulMatrOnVectColumn(new Vector(betaZ));
        Matrix covariance = transform * covarianceZ * transform.Transpose();
        var errors = new Vector(k);
        for (int j = 0; j < k; j++) errors[j] = Math.Sqrt(covariance[j, j]);

        double tss = 0;
        double weightedMean = 0;
        if (intercept >= 0 && prepared.WeightSum > 0)
        {
            for (int i = 0; i < n; i++) weightedMean += weights[i] * response[i];
            weightedMean /= prepared.WeightSum;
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

        return new LeastSquaresFit
        {
            Coefficients = beta,
            StandardErrors = errors,
            _tableFactory = () => CoefficientEstimate.Table(beta.ToArray(), errors.ToArray(), df),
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
            _condition = condition,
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
    /// Отражения Хаусхолдера на месте: возвращает R (k×k), каждая правая часть из <paramref name="rhs"/> заменяется на Qᵀ·rhs.
    /// </summary>
    private static Matrix HouseholderTriangularize(double[] a, IReadOnlyList<double[]> rhs, int m, int k)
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

            foreach (double[] side in rhs)
            {
                double dotRhs = 0;
                for (int i = j; i < m; i++) dotRhs += column[i] * side[i];
                double factorRhs = dotRhs / beta;
                for (int i = j; i < m; i++) side[i] -= factorRhs * column[i];
            }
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

        Matrix r = HouseholderTriangularize(a, [], n, k);
        double[] sigma = SingularValueDecomposition.Decompose(r).sigma;
        return sigma[0] / sigma[k - 1];
    }
}
