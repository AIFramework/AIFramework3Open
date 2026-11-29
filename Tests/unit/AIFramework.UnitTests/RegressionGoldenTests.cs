using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Канон МНК, логита и общих тестов регрессии против statsmodels 0.15 (<c>Golden/regression.json</c>, выгрузка
/// <c>Tools/MathGolden/export_regression_golden.py</c>).
/// </summary>
/// <remarks>
/// Наборы: обычные данные, малая выборка (p по t против нормального), многочлен степени 12 (обусловленность 7·10⁸),
/// сдвиг 10⁸ (эталон — та же модель в центрированных регрессорах: statsmodels сам здесь ошибается), две одинаковые
/// колонки (решение псевдообратной), взвешенный МНК.
/// </remarks>
public class RegressionGoldenTests
{
    private static readonly Lazy<JsonElement> s_data = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Golden", "regression.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    });

    private static IEnumerable<JsonElement> Ols => s_data.Value.GetProperty("ols").EnumerateArray();

    [Fact]
    public void Ols_CoefficientsErrorsAndFit_MatchStatsmodels()
    {
        foreach (JsonElement item in Ols)
        {
            string name = item.GetProperty("name").GetString()!;
            LeastSquaresFit fit = Fit(item);

            // Многочлен степени 12 обусловлен на 7·10⁸: отдельные коэффициенты определены лишь до cond·ε
            bool illConditioned = name.StartsWith("плохо", StringComparison.Ordinal);
            double coefficientTolerance = illConditioned ? 1e-6 : 1e-9;

            AssertClose(Read(item, "params"), fit.Coefficients, coefficientTolerance, name + ": β");
            AssertClose(Read(item, "bse"), fit.StandardErrors, illConditioned ? 1e-6 : 1e-8, name + ": ошибки");
            // У плохо обусловленного плана погрешность отдельного коэффициента — cond·ε·‖β‖ (здесь до 10⁻² при ‖β‖ ~ 10⁵),
            // поэтому t и p малого свободного члена сравнивать покомпонентно бессмысленно: и statsmodels, и канон отличаются
            // от точного счёта (mpmath, 50 знаков) в пределах этой границы
            if (!illConditioned)
            {
                AssertClose(Read(item, "pvalues"), new Vector([.. fit.Table.Select(r => r.PValue)]), 1e-9, name + ": p", absolute: true);
                AssertClose(Read(item, "conf_low"), new Vector([.. fit.Table.Select(r => r.Low)]), 1e-9, name + ": нижняя граница");
            }
            AssertClose(Read(item, "resid"), fit.Residuals, 1e-9, name + ": остатки", scaleBy: Read(item, "y"));

            Assert.Equal(item.GetProperty("rank").GetInt32(), fit.Rank);
            Assert.Equal(item.GetProperty("df_resid").GetDouble(), fit.DegreesOfFreedom);
            AssertScalar(item.GetProperty("rsquared").GetDouble(), fit.RSquared, 1e-10, name + ": R²");
            AssertScalar(item.GetProperty("rsquared_adj").GetDouble(), fit.AdjustedRSquared, 1e-10, name + ": скорр. R²");
            AssertScalar(item.GetProperty("ssr").GetDouble(), fit.ResidualSumOfSquares, 1e-9, name + ": RSS");
            AssertScalar(item.GetProperty("llf").GetDouble(), fit.LogLikelihood, 1e-10, name + ": ℓ");
            AssertScalar(item.GetProperty("aic").GetDouble(), fit.Aic, 1e-10, name + ": AIC");
            AssertScalar(item.GetProperty("bic").GetDouble(), fit.Bic, 1e-10, name + ": BIC");

            if (item.GetProperty("fvalue").ValueKind == JsonValueKind.Number)
            {
                AssertScalar(item.GetProperty("fvalue").GetDouble(), fit.FStatistic, 1e-8, name + ": F");
                AssertScalar(item.GetProperty("f_pvalue").GetDouble(), fit.FPValue, 1e-8, name + ": p(F)", absolute: true);
            }

            if (item.GetProperty("condition_number").GetDouble() < 1e6)
                AssertScalar(item.GetProperty("condition_number").GetDouble(), fit.ConditionNumber, 1e-8, name + ": обусловленность");
        }
    }

    [Fact]
    public void Ols_SmallSample_UsesStudentNotNormal()
    {
        JsonElement item = Ols.Single(c => c.GetProperty("name").GetString()!.StartsWith("малая", StringComparison.Ordinal));
        LeastSquaresFit fit = Fit(item);

        double t = fit.Table[1].Statistic;
        Assert.Equal(2 * StatInference.TSf(Math.Abs(t), 9), fit.Table[1].PValue, 12);
        Assert.NotEqual(2 * StatInference.NormalSf(Math.Abs(t)), fit.Table[1].PValue, 3);
    }

    [Fact]
    public void Ols_RobustCovariances_MatchStatsmodels()
    {
        foreach (JsonElement item in Ols.Where(c => c.TryGetProperty("HC0", out _)))
        {
            string name = item.GetProperty("name").GetString()!;
            if (name.StartsWith("две", StringComparison.Ordinal) || name.StartsWith("плохо", StringComparison.Ordinal)) continue;

            foreach ((string key, CovarianceKind kind) in new[]
            {
                ("HC0", CovarianceKind.Hc0), ("HC1", CovarianceKind.Hc1), ("HC2", CovarianceKind.Hc2), ("HC3", CovarianceKind.Hc3),
            })
            {
                LeastSquaresFit fit = Fit(item, new LeastSquaresOptions { Covariance = kind });
                AssertClose(Read(item.GetProperty(key), "bse"), fit.StandardErrors, 1e-8, $"{name}: {key}");
                AssertScalar(item.GetProperty(key).GetProperty("fvalue").GetDouble(), fit.FStatistic, 1e-8, $"{name}: F Вальда {key}");
            }

            JsonElement hac = item.GetProperty("HAC");
            LeastSquaresFit nw = Fit(item, new LeastSquaresOptions { Covariance = CovarianceKind.NeweyWest, Lags = hac.GetProperty("lags").GetInt32() });
            AssertClose(Read(hac, "bse"), nw.StandardErrors, 1e-8, name + ": Ньюи — Уэст");

            if (item.TryGetProperty("cluster", out JsonElement cluster))
            {
                int[] groups = [.. cluster.GetProperty("groups").EnumerateArray().Select(g => g.GetInt32())];
                LeastSquaresFit cl = Fit(item, new LeastSquaresOptions { Covariance = CovarianceKind.Clustered, Clusters = groups });
                AssertClose(Read(cluster, "bse"), cl.StandardErrors, 1e-8, name + ": кластерные");
            }
        }
    }

    [Fact]
    public void Ols_Warnings_ShowCollinearityAndOnlyIt()
    {
        foreach (JsonElement item in Ols)
        {
            string name = item.GetProperty("name").GetString()!;
            LeastSquaresFit fit = Fit(item);

            if (name.StartsWith("две", StringComparison.Ordinal))
                Assert.Contains(fit.Warnings, w => w.Contains("линейно зависимы", StringComparison.Ordinal) && w.Contains("ранг матрицы плана 2 из 3", StringComparison.Ordinal));
            else if (name.StartsWith("плохо", StringComparison.Ordinal))
                Assert.Contains(fit.Warnings, w => w.Contains("мультиколлинеарность", StringComparison.Ordinal));
            else
                Assert.Empty(fit.Warnings);
        }
    }

    [Fact]
    public void Ols_ExactFit_GivesCoefficientsAndUndefinedErrors()
    {
        // Прямая по двум точкам: n = r, как statsmodels — оценки есть, ошибки NaN
        var design = new Matrix(new[,] { { 1.0, 2.0 }, { 1.0, 5.0 } });
        LeastSquaresFit fit = OrdinaryLeastSquares.Fit(design, new Vector(new[] { 3.0, 9.0 }));

        Assert.Equal(-1, fit.Coefficients[0], 12);
        Assert.Equal(2, fit.Coefficients[1], 12);
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.True(double.IsNaN(fit.StandardErrors[1]));
        Assert.True(double.IsNaN(fit.Table[1].PValue));
        Assert.Contains(fit.Warnings, w => w.Contains("подгонка точная", StringComparison.Ordinal));
    }

    [Fact]
    public void Logit_MatchesStatsmodels()
    {
        JsonElement item = s_data.Value.GetProperty("logit");
        Matrix design = DesignWithConstant(item);
        LogitFit fit = BinaryLogit.Fit(design, Read(item, "y"));

        Assert.True(fit.Converged);
        Assert.Empty(fit.Warnings);
        AssertClose(Read(item, "params"), fit.Coefficients, 1e-9, "логит: β");
        AssertClose(Read(item, "bse"), new Vector([.. fit.Table.Select(r => r.StandardError)]), 1e-8, "логит: ошибки");
        AssertClose(Read(item, "pvalues"), new Vector([.. fit.Table.Select(r => r.PValue)]), 1e-9, "логит: p по нормальному закону", absolute: true);
        AssertClose(Read(item, "conf_low"), new Vector([.. fit.Table.Select(r => r.Low)]), 1e-8, "логит: интервал");
        AssertScalar(item.GetProperty("llf").GetDouble(), fit.LogLikelihood, 1e-11, "логит: ℓ");
        AssertScalar(item.GetProperty("llnull").GetDouble(), fit.NullLogLikelihood, 1e-9, "логит: ℓ₀ (statsmodels — итерациями, мы — формулой)");
        AssertScalar(item.GetProperty("prsquared").GetDouble(), fit.McFaddenRSquared, 1e-9, "логит: R² Макфаддена");
        AssertScalar(item.GetProperty("aic").GetDouble(), fit.Aic, 1e-11, "логит: AIC");
    }

    [Fact]
    public void Logit_PerfectSeparation_KeepsCoefficientsAndReportsUndefinedErrors()
    {
        var design = new Matrix(6, 2);
        var y = new Vector(new[] { 0.0, 0, 0, 1, 1, 1 });
        for (int i = 0; i < 6; i++) { design[i, 0] = 1; design[i, 1] = i; }

        LogitFit fit = BinaryLogit.Fit(design, y);

        Assert.All(fit.Coefficients, b => Assert.True(double.IsFinite(b)));
        Assert.Contains(fit.Warnings, w => w.Contains("Гессиан необратим", StringComparison.Ordinal) || w.Contains("не сошёлся", StringComparison.Ordinal));
    }

    [Fact]
    public void BreuschPagan_IsKoenkerVersion_AsStatsmodels()
    {
        JsonElement item = Ols.First();
        LeastSquaresFit fit = Fit(item);
        JsonElement expected = item.GetProperty("breusch_pagan");

        StatInference.TestResult test = StatInference.BreuschPaganTest(fit.Residuals, DesignWithConstant(item));

        AssertScalar(expected.GetProperty("lm").GetDouble(), test.Statistic, 1e-10, "Бройш — Паган: LM");
        AssertScalar(expected.GetProperty("lm_pvalue").GetDouble(), test.PValue, 1e-10, "Бройш — Паган: p", absolute: true);
    }

    [Fact]
    public void JarqueBera_OnResiduals_MatchesStatsmodels()
    {
        JsonElement item = Ols.First();
        double[] residuals = Fit(item).Residuals.ToArray();
        JsonElement expected = item.GetProperty("jarque_bera");

        StatInference.TestResult test = StatInference.JarqueBeraTest(
            Statistic.Skewness(residuals), Statistic.ExcessKurtosis(residuals), residuals.Length);

        AssertScalar(expected.GetProperty("statistic").GetDouble(), test.Statistic, 1e-10, "Жарк — Бера");
        AssertScalar(expected.GetProperty("pvalue").GetDouble(), test.PValue, 1e-10, "Жарк — Бера: p", absolute: true);
    }

    [Fact]
    public void LjungBox_MatchesStatsmodels()
    {
        JsonElement item = s_data.Value.GetProperty("ljung_box");
        double[] x = [.. Read(item, "series")];
        int lags = item.GetProperty("lags").GetInt32();
        double mean = x.Average(), denominator = x.Sum(v => (v - mean) * (v - mean));
        var acf = new double[lags];
        for (int k = 1; k <= lags; k++)
        {
            double sum = 0;
            for (int t = 0; t + k < x.Length; t++) sum += (x[t] - mean) * (x[t + k] - mean);
            acf[k - 1] = sum / denominator;
        }

        StatInference.TestResult test = StatInference.LjungBoxTest(x.Length, acf, lags);

        AssertScalar(item.GetProperty("statistic").GetDouble(), test.Statistic, 1e-11, "Льюнг — Бокс");
        AssertScalar(item.GetProperty("pvalue").GetDouble(), test.PValue, 1e-10, "Льюнг — Бокс: p", absolute: true);
    }

    [Fact]
    public void NestedF_MatchesStatsmodelsCompareFTest()
    {
        JsonElement item = s_data.Value.GetProperty("nested_f");
        StatInference.TestResult test = StatInference.NestedFTest(
            item.GetProperty("rss_restricted").GetDouble(), item.GetProperty("rss_full").GetDouble(),
            item.GetProperty("restrictions").GetInt32(), item.GetProperty("df_resid").GetDouble());

        AssertScalar(item.GetProperty("f").GetDouble(), test.Statistic, 1e-12, "F по RSS");
        AssertScalar(item.GetProperty("pvalue").GetDouble(), test.PValue, 1e-11, "F по RSS: p", absolute: true);
    }

    [Fact]
    public void JohansenCriticalValues_AreStatsmodelsTable()
    {
        JsonElement item = s_data.Value.GetProperty("johansen");
        double[] levels = [0.90, 0.95, 0.99];

        foreach ((string key, bool trace) in new[] { ("trace", true), ("max_eigen", false) })
        {
            int r = 1;
            foreach (JsonElement row in item.GetProperty(key).EnumerateArray())
            {
                double[] values = [.. row.EnumerateArray().Select(v => v.GetDouble())];
                for (int c = 0; c < 3; c++)
                    Assert.Equal(values[c], StatInference.JohansenCriticalValue(r, levels[c], trace));
                r++;
            }
        }

        // Э2: на один общий тренд 95-процентное значение следа — 3.84, а не 9.24 прежней таблицы
        Assert.Equal(3.8415, StatInference.JohansenCriticalValue(1));
    }

    [Fact]
    public void Hausman_FullMatrixForm_EqualsQuadraticFormWhenDifferenceIsPositiveDefinite()
    {
        var consistent = new Vector(new[] { 1.0, 2.0 });
        var efficient = new Vector(new[] { 0.8, 2.3 });
        var vc = new Matrix(new[,] { { 0.05, 0.01 }, { 0.01, 0.04 } });
        var ve = new Matrix(new[,] { { 0.02, 0.005 }, { 0.005, 0.01 } });

        (StatInference.TestResult test, int df) = StatInference.HausmanTest(consistent, efficient, vc, ve);

        // d = (0.2, −0.3), V = [[0.03, 0.005], [0.005, 0.03]]: H = dᵀV⁻¹d
        double det = (0.03 * 0.03) - (0.005 * 0.005);
        double expected = ((0.2 * 0.2 * 0.03) - (2 * 0.2 * -0.3 * 0.005) + (0.3 * 0.3 * 0.03)) / det;
        Assert.Equal(2, df);
        Assert.Equal(expected, test.Statistic, 10);
        Assert.Equal(StatInference.ChiSquaredSf(expected, 2), test.PValue, 12);
    }

    // --- помощники ---

    private static LeastSquaresFit Fit(JsonElement item, LeastSquaresOptions? options = null)
    {
        options ??= new LeastSquaresOptions();
        if (item.GetProperty("weights").ValueKind == JsonValueKind.Array)
            options = options with { Weights = Read(item, "weights") };

        return OrdinaryLeastSquares.Fit(DesignWithConstant(item), Read(item, "y"), options);
    }

    private static Matrix DesignWithConstant(JsonElement item)
    {
        double[][] rows = [.. item.GetProperty("x").EnumerateArray().Select(r => r.EnumerateArray().Select(v => v.GetDouble()).ToArray())];
        int k = rows[0].Length + 1;
        var design = new Matrix(rows.Length, k);
        for (int i = 0; i < rows.Length; i++)
        {
            design[i, 0] = 1;
            for (int j = 1; j < k; j++) design[i, j] = rows[i][j - 1];
        }

        return design;
    }

    private static Vector Read(JsonElement item, string key) => new([.. item.GetProperty(key).EnumerateArray().Select(v => v.GetDouble())]);

    private static void AssertClose(Vector expected, Vector actual, double tolerance, string label, bool absolute = false, Vector? scaleBy = null)
    {
        Assert.Equal(expected.Count, actual.Count);
        double scale = scaleBy is not null ? scaleBy.Max(Math.Abs) : Math.Max(expected.Max(Math.Abs), 1e-300);

        for (int i = 0; i < expected.Count; i++)
        {
            double allowed = absolute ? tolerance : tolerance * scale;
            Assert.True(Math.Abs(expected[i] - actual[i]) <= allowed, $"{label} [{i}]: {actual[i]:R}, эталон {expected[i]:R}");
        }
    }

    private static void AssertScalar(double expected, double actual, double tolerance, string label, bool absolute = false)
    {
        double allowed = absolute ? tolerance : tolerance * Math.Max(Math.Abs(expected), 1e-300);
        Assert.True(Math.Abs(expected - actual) <= allowed, $"{label}: {actual:R}, эталон {expected:R}");
    }
}
