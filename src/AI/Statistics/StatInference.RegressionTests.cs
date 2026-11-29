using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;

namespace AI.Statistics;

/// <summary>
/// Общие тесты регрессионных моделей: Бройш — Паган, F по суммам квадратов, Хаусман, информационные критерии,
/// критические значения Йохансена. Одна реализация на фреймворк; эконометрика и ML берут их отсюда.
/// </summary>
public static partial class StatInference
{
    /// <summary>
    /// Тест Бройша — Пагана на гетероскедастичность в версии Кенкера (как <c>het_breuschpagan</c> statsmodels):
    /// LM = n·R² вспомогательной регрессии квадратов остатков на регрессоры, χ² с k − 1 степенями свободы.
    /// </summary>
    /// <param name="residuals">Остатки основной регрессии.</param>
    /// <param name="regressors">Матрица регрессоров вспомогательной регрессии со столбцом констант.</param>
    /// <param name="alpha">Уровень значимости.</param>
    /// <returns>LM-статистика, p-значение, вывод и критическое значение χ².</returns>
    public static TestResult BreuschPaganTest(Vector residuals, Matrix regressors, double alpha = 0.05)
    {
        ArgumentNullException.ThrowIfNull(residuals);
        ArgumentNullException.ThrowIfNull(regressors);

        var squared = new Vector(residuals.Count);
        for (int i = 0; i < residuals.Count; i++) squared[i] = residuals[i] * residuals[i];

        LeastSquaresFit auxiliary = OrdinaryLeastSquares.Fit(regressors, squared);
        int df = auxiliary.ModelDegreesOfFreedom;
        double lm = residuals.Count * auxiliary.RSquared;
        double critical = ChiSquaredQuantile(1 - alpha, df);

        return new TestResult
        {
            Statistic = lm,
            PValue = ChiSquaredSf(lm, df),
            Reject = lm > critical,
            CriticalLower = 0,
            CriticalUpper = critical,
        };
    }

    /// <summary>
    /// F-тест вложенных линейных моделей по суммам квадратов остатков:
    /// F = ((RSSᵣ − RSS) / q) / (RSS / df), распределение F(q, df).
    /// </summary>
    /// <param name="rssRestricted">RSS ограниченной модели.</param>
    /// <param name="rssFull">RSS полной модели.</param>
    /// <param name="restrictions">Число ограничений q.</param>
    /// <param name="residualDegreesOfFreedom">Остаточные степени свободы полной модели.</param>
    /// <param name="alpha">Уровень значимости.</param>
    public static TestResult NestedFTest(double rssRestricted, double rssFull, int restrictions, double residualDegreesOfFreedom, double alpha = 0.05)
    {
        if (restrictions <= 0) throw new ArgumentOutOfRangeException(nameof(restrictions));
        if (!(residualDegreesOfFreedom > 0)) throw new ArgumentOutOfRangeException(nameof(residualDegreesOfFreedom));

        double f = (rssRestricted - rssFull) / restrictions / (rssFull / residualDegreesOfFreedom);
        double critical = FQuantile(1 - alpha, restrictions, residualDegreesOfFreedom);

        return new TestResult
        {
            Statistic = f,
            PValue = FSf(f, restrictions, residualDegreesOfFreedom),
            Reject = f > critical,
            CriticalLower = 0,
            CriticalUpper = critical,
        };
    }

    /// <summary>
    /// Тест Хаусмана: H = dᵀ·(V_c − V_e)⁺·d, d = b_c − b_e, χ² со степенями свободы, равными рангу разности ковариаций.
    /// </summary>
    /// <remarks>
    /// Разность ковариаций в конечной выборке бывает не положительно определена; тогда берётся псевдообратная по
    /// положительной части спектра (как в Stata <c>hausman</c>), а степени свободы — её ранг. Коэффициенты не
    /// выбрасываются по одному: диагональная форма теряет ковариации между оценками.
    /// </remarks>
    /// <param name="consistent">Оценки, состоятельные и при нарушении гипотезы (фиксированные эффекты, 2МНК).</param>
    /// <param name="efficient">Оценки, эффективные при гипотезе (случайные эффекты, МНК).</param>
    /// <param name="consistentCovariance">Ковариация состоятельных оценок.</param>
    /// <param name="efficientCovariance">Ковариация эффективных оценок.</param>
    /// <param name="alpha">Уровень значимости.</param>
    /// <returns>Статистика, p-значение; <see cref="TestResult.CriticalUpper"/> — критическое χ²; при нулевом ранге — NaN.</returns>
    public static (TestResult Result, int DegreesOfFreedom) HausmanTest(
        Vector consistent, Vector efficient, Matrix consistentCovariance, Matrix efficientCovariance, double alpha = 0.05)
    {
        int k = consistent.Count;
        if (efficient.Count != k || consistentCovariance.Height != k || efficientCovariance.Height != k)
            throw new ArgumentException("Размерности оценок и ковариаций теста Хаусмана не согласованы.");

        var d = new Vector(k);
        for (int j = 0; j < k; j++) d[j] = consistent[j] - efficient[j];

        Matrix difference = consistentCovariance - efficientCovariance;
        (Matrix vectors, Vector values) = SignedSpectrum(difference);

        double largest = 0;
        for (int j = 0; j < k; j++) largest = Math.Max(largest, Math.Abs(values[j]));
        double tolerance = largest * k * 2.220446049250313e-16;

        double h = 0;
        int rank = 0;
        for (int s = 0; s < k; s++)
        {
            if (values[s] <= tolerance) continue;
            double projection = 0;
            for (int i = 0; i < k; i++) projection += vectors[i, s] * d[i];
            h += projection * projection / values[s];
            rank++;
        }

        if (rank == 0)
            return (new TestResult { Statistic = double.NaN, PValue = double.NaN, CriticalUpper = double.NaN }, 0);

        double critical = ChiSquaredQuantile(1 - alpha, rank);
        return (new TestResult
        {
            Statistic = h,
            PValue = ChiSquaredSf(h, rank),
            Reject = h > critical,
            CriticalLower = 0,
            CriticalUpper = critical,
        }, rank);
    }

    /// <summary>Информационные критерии Акаике и Шварца: AIC = −2ℓ + 2k, BIC = −2ℓ + k·ln n.</summary>
    /// <param name="logLikelihood">Логарифм правдоподобия.</param>
    /// <param name="parameters">Число оцениваемых параметров.</param>
    /// <param name="observations">Число наблюдений.</param>
    public static (double Aic, double Bic) InformationCriteria(double logLikelihood, int parameters, int observations) =>
        ((-2 * logLikelihood) + (2 * parameters), (-2 * logLikelihood) + (parameters * Math.Log(observations)));

    /// <summary>
    /// Критическое значение теста Йохансена при константе вне коинтеграционного соотношения (statsmodels
    /// <c>coint_johansen(det_order = 0)</c>, таблицы Остервальд-Ленума / МакКиннона — Хауга — Мичелиса).
    /// </summary>
    /// <param name="commonTrends">Число общих стохастических трендов n − r (от 1 до 12).</param>
    /// <param name="level">Уровень: 0.90, 0.95 или 0.99.</param>
    /// <param name="trace">Статистика следа (<c>true</c>) или максимального собственного числа.</param>
    public static double JohansenCriticalValue(int commonTrends, double level = 0.95, bool trace = true)
    {
        if (commonTrends is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(commonTrends), "Таблица Йохансена задана для 1–12 общих трендов.");

        int column = level switch
        {
            0.90 => 0,
            0.95 => 1,
            0.99 => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(level), "Уровни таблицы: 0.90, 0.95, 0.99."),
        };

        return (trace ? JohansenTrace : JohansenMaxEigen)[commonTrends - 1, column];
    }

    private static readonly double[,] JohansenTrace =
    {
        { 2.7055, 3.8415, 6.6349 }, { 13.4294, 15.4943, 19.9349 }, { 27.0669, 29.7961, 35.4628 },
        { 44.4929, 47.8545, 54.6815 }, { 65.8202, 69.8189, 77.8202 }, { 91.109, 95.7542, 104.9637 },
        { 120.3673, 125.6185, 135.9825 }, { 153.6341, 159.529, 171.0905 }, { 190.8714, 197.3772, 210.0366 },
        { 232.103, 239.2468, 253.2526 }, { 277.374, 285.1402, 300.2821 }, { 326.5354, 334.9795, 351.215 },
    };

    private static readonly double[,] JohansenMaxEigen =
    {
        { 2.7055, 3.8415, 6.6349 }, { 12.2971, 14.2639, 18.52 }, { 18.8928, 21.1314, 25.865 },
        { 25.1236, 27.5858, 32.7172 }, { 31.2379, 33.8777, 39.3693 }, { 37.2786, 40.0763, 45.8662 },
        { 43.2947, 46.2299, 52.3069 }, { 49.2855, 52.3622, 58.6634 }, { 55.2412, 58.4332, 64.996 },
        { 61.2041, 64.504, 71.2525 }, { 67.1307, 70.5392, 77.4877 }, { 73.0563, 76.5734, 83.7105 },
    };

    // Квантиль F обращением хвоста FSf (своего обратного F в ядре нет)
    private static double FQuantile(double p, double df1, double df2)
    {
        double target = 1 - p;
        double lower = 0, upper = 1;
        while (FSf(upper, df1, df2) > target) upper *= 2;

        return RootFinder.Brent(x => FSf(x, df1, df2) - target, lower, upper).Root;
    }

    // Спектр симметричной матрицы со знаками: векторы — из сингулярного разложения, числа — отношения Рэлея
    private static (Matrix Vectors, Vector Values) SignedSpectrum(Matrix matrix)
    {
        // (собственные числа ClassicMath ядру не видны; при равных |λ| разного знака векторы могут смешаться)
        (Matrix u, double[] sigma, _) = SingularValueDecomposition.Decompose(matrix);
        int k = sigma.Length;
        var values = new Vector(k);
        for (int s = 0; s < k; s++)
        {
            var column = new Vector(k);
            for (int i = 0; i < k; i++) column[i] = u[i, s];
            values[s] = matrix.QuadraticForm(column);
        }

        return (u, values);
    }
}
