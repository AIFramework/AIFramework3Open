using System.Reflection;
using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.Econometrics;
using AI.Economics.Experiments;
using AI.Economics.Pricing;
using AI.Statistics;
using Xunit;

namespace AI.Economics.UnitTests;

/// <summary>
/// Исправления эконометрики (вторая волна, этап 3) против statsmodels и scipy.
/// </summary>
/// <remarks>
/// Эталоны выгружены скриптом Tools/EconGolden/export_econ_fixes_golden.py в Golden/econometrics_fixes.json.
/// Свойства, у которых эталон — распределение, а не число (выбор порядка VAR, размер теста Саргана), проверяются
/// имитацией с фиксированным зерном.
/// </remarks>
public class EconometricsFixesGoldenTests
{
    private static readonly Lazy<JsonElement> s_data = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Golden", "econometrics_fixes.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    });

    // --- панель: степени свободы с поглощёнными эффектами, Хаусман при общей σ ---

    [Fact]
    public void FixedEffects_StandardErrors_MatchLsdv()
    {
        JsonElement golden = s_data.Value.GetProperty("panel");
        PanelDataset dataset = Panel(golden);

        PanelResult classical = PanelData.Fit(dataset, PanelEstimator.FixedEffects, RobustVariance.Classical);
        PanelResult hc1 = PanelData.Fit(dataset, PanelEstimator.FixedEffects, RobustVariance.Hc1);
        PanelResult clustered = PanelData.Fit(dataset, PanelEstimator.FixedEffects, RobustVariance.Clustered);

        double[] beta = Doubles(golden.GetProperty("fe_beta"));
        double[] seClassical = Doubles(golden.GetProperty("fe_se_classical"));
        double[] seHc1 = Doubles(golden.GetProperty("fe_se_hc1"));
        double[] seCluster = Doubles(golden.GetProperty("fe_se_cluster"));

        for (int j = 0; j < 2; j++)
        {
            AssertRelative(beta[j], classical.Coefficients[j].Estimate, 1e-12);
            AssertRelative(seClassical[j], classical.Coefficients[j].StandardError, 1e-10);
            AssertRelative(seHc1[j], hc1.Coefficients[j].StandardError, 1e-10);
            AssertRelative(seCluster[j], clustered.Coefficients[j].StandardError, 1e-10);
        }

        AssertRelative(golden.GetProperty("fe_sigma").GetDouble(), classical.ResidualScale, 1e-12);
        AssertRelative(golden.GetProperty("fe_sigma").GetDouble(), classical.SigmaError, 1e-12);
        Assert.Equal(golden.GetProperty("fe_df").GetDouble(), classical.ResidualDegreesOfFreedom);
    }

    [Fact]
    public void RandomEffects_AndHausman_MatchSigmaMore()
    {
        JsonElement golden = s_data.Value.GetProperty("panel");
        PanelDataset dataset = Panel(golden);

        // Тест не зависит от того, с какими ошибками оценены модели: сравнение — при общей σ эффективной оценки
        PanelResult fixedEffects = PanelData.Fit(dataset, PanelEstimator.FixedEffects, clusterByUnit: true);
        PanelResult randomEffects = PanelData.Fit(dataset, PanelEstimator.RandomEffects, clusterByUnit: false);

        AssertRelative(golden.GetProperty("re_theta").GetDouble(), randomEffects.Theta, 1e-12);
        AssertRelative(golden.GetProperty("re_sigma_unit").GetDouble(), randomEffects.SigmaUnit, 1e-12);

        double[] beta = Doubles(golden.GetProperty("re_beta"));
        for (int j = 0; j < 2; j++) AssertRelative(beta[j], randomEffects.Coefficients[j + 1].Estimate, 1e-12);

        HausmanResult hausman = PanelData.Hausman(fixedEffects, randomEffects);

        AssertRelative(golden.GetProperty("hausman").GetDouble(), hausman.Statistic, 1e-9);
        AssertRelative(golden.GetProperty("hausman_p").GetDouble(), hausman.PValue, 1e-6);
        Assert.Equal(2, hausman.DegreesOfFreedom);
    }

    [Theory]
    [InlineData("balanced")]
    [InlineData("unbalanced")]
    public void TwoWayEffects_MatchLsdv(string name)
    {
        JsonElement golden = Case("two_way", name);
        double[][] rows = [.. golden.GetProperty("rows").EnumerateArray().Select(Doubles)];

        List<PriceObservation> observations =
            [.. rows.Select(r => new PriceObservation { Price = r[0], Quantity = r[1], Unit = (int)r[2], Period = (int)r[3] })];
        ElasticityResult elasticity = DemandElasticity.Estimate(observations, ElasticityEstimator.PanelFixedEffects);

        AssertRelative(golden.GetProperty("elasticity").GetDouble(), elasticity.Elasticity, 1e-10);
        AssertRelative(golden.GetProperty("standard_error").GetDouble(), elasticity.StandardError, 1e-9);
        AssertRelative(golden.GetProperty("p_value").GetDouble(), elasticity.PValue, 1e-6);
        Assert.Equal(rows.Length, elasticity.Observations);

        var x = new Matrix(rows.Length, 1);
        for (int i = 0; i < rows.Length; i++) x[i, 0] = Math.Log(rows[i][0]);

        var dataset = new PanelDataset
        {
            Regressors = x,
            Response = new Vector([.. rows.Select(r => Math.Log(r[1]))]),
            Units = [.. rows.Select(r => (int)r[2])],
            Periods = [.. rows.Select(r => (int)r[3])],
            Names = ["lnP"],
        };

        // Некластерные ошибки: прежде к отклику прибавлялось общее среднее и попадало в остатки (1,4228 против 0,1151)
        PanelResult hc1 = PanelData.Fit(dataset, PanelEstimator.TwoWayFixedEffects, clusterByUnit: false);
        Assert.Equal(golden.GetProperty("df").GetDouble(), hc1.ResidualDegreesOfFreedom);
        Assert.InRange(hc1.Coefficients[0].StandardError, 0.5 * elasticity.StandardError, 2 * elasticity.StandardError);
        Assert.InRange(hc1.RSquared, 0, 1);
    }

    // --- тобит и отрицательная биномиальная: нулевые правдоподобия, расчётные значения ---

    [Fact]
    public void Tobit_NullLikelihood_AndFittedValues_MatchReference()
    {
        JsonElement golden = s_data.Value.GetProperty("limited_dependent");
        LimitedDependentResult tobit = LimitedDependent.Fit(
            ToMatrix(golden.GetProperty("x")), new Vector(Doubles(golden.GetProperty("y_tobit"))), LimitedDependentModel.Tobit);

        Assert.Equal(golden.GetProperty("tobit_llf").GetDouble(), tobit.LogLikelihood, 1e-4);
        Assert.Equal(golden.GetProperty("tobit_llnull").GetDouble(), tobit.NullLogLikelihood, 1e-4);
        Assert.Equal(golden.GetProperty("tobit_mcfadden").GetDouble(), tobit.McFaddenRSquared, 1e-6);
        Assert.Equal(golden.GetProperty("tobit_fitted_mean").GetDouble(), tobit.Fitted.Average(), 1e-4);
        Assert.Equal(golden.GetProperty("tobit_fitted0").GetDouble(), tobit.Fitted[0], 1e-4);
    }

    [Fact]
    public void NegativeBinomial_NullLikelihood_FitsOwnDispersion()
    {
        JsonElement golden = s_data.Value.GetProperty("limited_dependent");
        LimitedDependentResult negbin = LimitedDependent.Fit(
            ToMatrix(golden.GetProperty("x")), new Vector(Doubles(golden.GetProperty("y_negbin"))),
            LimitedDependentModel.NegativeBinomial);

        Assert.Equal(golden.GetProperty("negbin_llf").GetDouble(), negbin.LogLikelihood, 1e-3);
        Assert.Equal(golden.GetProperty("negbin_llnull").GetDouble(), negbin.NullLogLikelihood, 1e-3);
    }

    // --- гипергеометрическая функция у единицы ---

    [Fact]
    public void Hyp2F1_MatchesScipy_NearOne()
    {
        MethodInfo hyp = typeof(PanelData).Assembly.GetType("AI.Econometrics.Numerics.EconMath")!
            .GetMethod("Hyp2F1", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

        foreach (JsonElement item in s_data.Value.GetProperty("hyp2f1").EnumerateArray())
        {
            double a = item.GetProperty("a").GetDouble(), b = item.GetProperty("b").GetDouble();
            double c = item.GetProperty("c").GetDouble(), z = item.GetProperty("z").GetDouble();
            double actual = (double)hyp.Invoke(null, [a, b, c, z])!;

            AssertRelative(item.GetProperty("value").GetDouble(), actual, 1e-9);
        }
    }

    // --- критерий Уэлча и CUPED ---

    [Theory]
    [InlineData("unequal")]
    [InlineData("small")]
    public void Welch_UsesFractionalDegreesOfFreedom(string name)
    {
        JsonElement golden = Case("welch", name);
        double[] a = Doubles(golden.GetProperty("a")), b = Doubles(golden.GetProperty("b"));
        (double ma, double va, _) = StatUtils.MeanAndVariance(a, skipNaN: false);
        (double mb, double vb, _) = StatUtils.MeanAndVariance(b, skipNaN: false);

        StatInference.TestResult test = StatInference.TTestTwoSample(ma, Math.Sqrt(va), a.Length, mb, Math.Sqrt(vb), b.Length);

        AssertRelative(golden.GetProperty("statistic").GetDouble(), test.Statistic, 1e-12);
        AssertRelative(golden.GetProperty("p_value").GetDouble(), test.PValue, 1e-9);
    }

    [Fact]
    public void Cuped_PValues_AreWelch()
    {
        JsonElement golden = s_data.Value.GetProperty("cuped");
        CupedResult cuped = Cuped.Apply(
            new Vector(Doubles(golden.GetProperty("control_pre"))), new Vector(Doubles(golden.GetProperty("control_post"))),
            new Vector(Doubles(golden.GetProperty("treatment_pre"))), new Vector(Doubles(golden.GetProperty("treatment_post"))));

        AssertRelative(golden.GetProperty("theta").GetDouble(), cuped.Theta, 1e-12);
        AssertRelative(golden.GetProperty("raw_p").GetDouble(), cuped.RawPValue, 1e-9);
        AssertRelative(golden.GetProperty("adjusted_p").GetDouble(), cuped.AdjustedPValue, 1e-9);
        AssertRelative(golden.GetProperty("adjusted_low").GetDouble(), cuped.AdjustedConfidenceLow, 1e-9);
        AssertRelative(golden.GetProperty("adjusted_high").GetDouble(), cuped.AdjustedConfidenceHigh, 1e-9);
    }

    // --- EGARCH: прогноз на шаг знает последний шок ---

    [Fact]
    public void Egarch_OneStepForecast_UsesLastShock()
    {
        var rng = new Random(20261130);
        int n = 600;
        var returns = new Vector(n);
        double logVariance = 0;
        for (int t = 0; t < n; t++)
        {
            double z = Normal(rng);
            returns[t] = Math.Exp(logVariance / 2) * z;
            logVariance = -0.05 + (0.2 * (Math.Abs(z) - Math.Sqrt(2 / Math.PI))) - (0.1 * z) + (0.9 * logVariance);
        }

        GarchResult fit = Garch.Fit(returns, GarchModel.Egarch, 5);

        double last = fit.ConditionalVolatility[n - 1] * fit.ConditionalVolatility[n - 1];
        double shock = (returns[n - 1] - fit.Mean) / Math.Sqrt(last);
        double expected = Math.Sqrt(Math.Exp(
            fit.Omega + (fit.Alpha * (Math.Abs(shock) - Math.Sqrt(2 / Math.PI))) + (fit.Gamma * shock) + (fit.Beta * Math.Log(last))));

        AssertRelative(expected, fit.Forecast[0], 1e-12);
    }

    // --- VAR: порядок по критериям на общей выборке ---

    [Fact]
    public void VarSelectOrder_OnVar1_PrefersOrderOne()
    {
        var rng = new Random(15);
        int chosenOne = 0, replications = 100;

        for (int r = 0; r < replications; r++)
        {
            var data = new Matrix(60, 2);
            double a = 0, b = 0;
            for (int t = -50; t < 60; t++)
            {
                (a, b) = ((0.5 * a) + (0.1 * b) + Normal(rng), (0.4 * b) + Normal(rng));
                if (t >= 0) { data[t, 0] = a; data[t, 1] = b; }
            }

            if (VectorAutoregression.SelectOrder(data, 6).Order == 1) chosenOne++;
        }

        // statsmodels select_order на тех же условиях — около 80 %; прежде (выборки разной длины) — 3 %
        Assert.InRange(chosenOne, 65, 100);
    }

    // --- Сарган: размер теста при верных инструментах ---

    [Fact]
    public void ArellanoBond_Sargan_HasNominalScale()
    {
        var rng = new Random(15);
        int units = 100, periods = 6, burn = 20, replications = 40;
        double ratio = 0;
        int degrees = 0;

        for (int r = 0; r < replications; r++)
        {
            var x = new Matrix(units * periods, 1);
            var y = new Vector(units * periods);
            var unitIds = new int[units * periods];
            var periodIds = new int[units * periods];

            for (int u = 0; u < units; u++)
            {
                double effect = Normal(rng), level = 0;
                for (int t = -burn; t < periods; t++)
                {
                    double regressor = Normal(rng);
                    level = (0.5 * level) + regressor + effect + Normal(rng);
                    if (t < 0) continue;

                    int row = (u * periods) + t;
                    x[row, 0] = regressor;
                    y[row] = level;
                    unitIds[row] = u;
                    periodIds[row] = t;
                }
            }

            var dataset = new PanelDataset { Regressors = x, Response = y, Units = unitIds, Periods = periodIds, Names = ["x"] };
            DynamicPanelResult result = DynamicPanel.ArellanoBond(dataset);
            degrees = result.Instruments - 2;
            ratio += result.SarganStatistic / degrees;
        }

        // Среднее χ²(df)/df — единица; прежде статистика была вдвое меньше (0,49)
        Assert.InRange(ratio / replications, 0.8, 1.25);
    }

    // --- разность разностей: невыявляемый эффект — NaN, а не ноль ---

    [Fact]
    public void DifferenceInDifferences_UnidentifiedTwoWay_IsNaN()
    {
        // Все объекты обработаны в один период: воздействие совпадает с фиктивной периода
        var observations = new List<DidObservation>();
        var rng = new Random(3);
        for (int unit = 0; unit < 6; unit++)
            for (int period = 1; period <= 4; period++)
                observations.Add(new DidObservation(unit, period, unit + period + (period >= 3 ? 2 : 0) + (0.1 * Normal(rng)), 3));

        DidResult result = DifferenceInDifferences.Estimate(observations, bootstrapSamples: 20);

        Assert.True(double.IsNaN(result.TwoWayFixedEffects));
    }

    // --- служебное ---

    private static PanelDataset Panel(JsonElement golden) => new()
    {
        Regressors = ToMatrix(golden.GetProperty("x")),
        Response = new Vector(Doubles(golden.GetProperty("y"))),
        Units = [.. golden.GetProperty("unit").EnumerateArray().Select(v => v.GetInt32())],
        Periods = [.. golden.GetProperty("period").EnumerateArray().Select(v => v.GetInt32())],
        Names = ["x1", "x2"],
    };

    private static JsonElement Case(string section, string name) =>
        s_data.Value.GetProperty(section).EnumerateArray().First(item => item.GetProperty("name").GetString() == name);

    private static double[] Doubles(JsonElement element) => [.. element.EnumerateArray().Select(v => v.GetDouble())];

    private static Matrix ToMatrix(JsonElement element)
    {
        double[][] rows = [.. element.EnumerateArray().Select(Doubles)];
        var matrix = new Matrix(rows.Length, rows[0].Length);
        for (int i = 0; i < rows.Length; i++)
            for (int j = 0; j < rows[0].Length; j++) matrix[i, j] = rows[i][j];
        return matrix;
    }

    private static double Normal(Random rng)
    {
        double u1 = 1 - rng.NextDouble(), u2 = rng.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    private static void AssertRelative(double expected, double actual, double tolerance) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance * Math.Max(1, Math.Abs(expected)),
            $"ожидалось {expected:R}, получено {actual:R}");
}
