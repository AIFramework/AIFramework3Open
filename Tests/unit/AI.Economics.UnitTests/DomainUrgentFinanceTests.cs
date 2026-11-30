using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.Economics.Clv;
using AI.Economics.Credit;
using AI.Economics.Forecasting;
using ArimaOrder = AI.Econometrics.ArimaOrder;
using AI.Economics.Risk;
using Xunit;

namespace AI.Economics.UnitTests;

/// <summary>
/// Срочные ошибки финансов и продукта (разведка domain-duplicates §5.1, Д11): эталоны стендов domain\harness.
/// </summary>
public sealed class DomainUrgentFinanceTests
{
    /// <summary>Ф2: все баллы равны — KS 0 (scipy ks_2samp), ROC — диагональ из двух точек (было KS = 1).</summary>
    [Fact]
    public void Ks_WithTiedScores_IsZero()
    {
        var scores = new Vector([0.3, 0.3, 0.3, 0.3, 0.3, 0.3]);
        bool[] defaults = [true, false, true, false, false, true];

        ScoreQuality quality = ScoreMetrics.Evaluate(scores, defaults, calibrationBins: 2);

        Assert.Equal(0, quality.Ks);
        Assert.Equal(0.5, quality.Auc, 12);
        Assert.Equal([0.0, 1.0], quality.RocFalsePositive.ToArray());
        Assert.Equal([0.0, 1.0], quality.RocTruePositive.ToArray());
    }

    /// <summary>
    /// Ф3: 5 пробоев из 250 врозь — статистика независимости Кристофферсена 0,20493 (было 0); по базельской таблице
    /// 5 пробоев из 250 при 99 % — жёлтая зона (было «зелёная» по правилу E + 2√E).
    /// </summary>
    [Fact]
    public void Christoffersen_WithoutConsecutiveBreaches_AndBaselZone()
    {
        var returns = new Vector(250);
        var forecasts = new Vector(250);
        for (int i = 0; i < 250; i++)
        {
            forecasts[i] = 0.02;
            returns[i] = i % 50 == 25 ? -0.05 : 0.001;
        }

        BacktestVarResult result = VarBacktesting.Backtest(returns, forecasts, 0.99);

        Assert.Equal(0.20493237652149787, result.IndependenceStatistic, 1e-10);
        Assert.Equal("жёлтая", result.TrafficLight);
    }

    [Theory]
    [InlineData(4, "зелёная")]
    [InlineData(9, "жёлтая")]
    [InlineData(10, "красная")]
    public void TrafficLight_FollowsBaselTable(int breaches, string zone)
    {
        var returns = new Vector(250);
        var forecasts = new Vector(250);
        for (int i = 0; i < 250; i++)
        {
            forecasts[i] = 0.02;
            returns[i] = i < breaches ? -0.05 : 0.001;
        }

        Assert.Equal(zone, VarBacktesting.Backtest(returns, forecasts, 0.99).TrafficLight);
    }

    /// <summary>
    /// Ф1: граница MeanVariance через QpSolver. Эталон — scipy SLSQP на стенде (μ = [0,08; 0,12; 0,04; 0,15]): прежде все
    /// 25 точек были мимо, 13 из них — равные веса (доходность 0,0975, риск 0,1666).
    /// </summary>
    [Fact]
    public void MeanVariance_Frontier_MatchesExactQp()
    {
        var sigma = new Matrix(new double[,]
        {
            { 0.0400, 0.0180, 0.0020, 0.0150 },
            { 0.0180, 0.0900, 0.0060, 0.0300 },
            { 0.0020, 0.0060, 0.0100, 0.0010 },
            { 0.0150, 0.0300, 0.0010, 0.1600 },
        });
        var mu = new Vector([0.08, 0.12, 0.04, 0.15]);
        double[] exactRisk =
        [
            0.1000, 0.0937, 0.0919, 0.0926, 0.0951, 0.0994, 0.1052, 0.1123, 0.1205, 0.1295, 0.1391, 0.1494, 0.1601,
            0.1711, 0.1825, 0.1941, 0.2059, 0.2183, 0.2325, 0.2483, 0.2653, 0.2842, 0.3135, 0.3531, 0.4000,
        ];

        AI.Economics.Portfolio.OptimizationResult result = AI.Economics.Portfolio.MeanVariance.Optimize(mu, sigma, null, 0.02, null, 25);

        for (int i = 0; i < 25; i++)
        {
            double target = 0.04 + (i * 0.11 / 24);
            Assert.Equal(target, result.Frontier[i].Return, 1e-9);
            Assert.Equal(exactRisk[i], result.Frontier[i].Risk, 6e-5);
        }

        Assert.Equal(0.09186244007313299, result.MinimumVariance!.Risk, 1e-9);
        Assert.Equal(0.0, result.MinimumVariance.Weights[1], 1e-9);
    }

    /// <summary>П2: параметры CDNOW (s = 0,606 &lt; 1) — ожидаемые покупки 1,455123 (mpmath), было 0.</summary>
    [Fact]
    public void ParetoNbd_ExpectedTransactions_WhenShapeBelowOne()
    {
        var model = new ParetoNbdModel();
        foreach ((string name, double value) in new[] { ("R", 0.553), ("Alpha", 10.578), ("S", 0.606), ("Beta", 11.669) })
            typeof(ParetoNbdModel).GetProperty(name)!.SetValue(model, value);

        var customer = new CustomerSummary { Frequency = 2, Recency = 30.43, Age = 38.86 };

        Assert.Equal(0.869168, model.ProbabilityAlive(customer), 1e-6);
        Assert.Equal(1.455123, model.ExpectedTransactions(customer, 39), 1e-5);
    }

    /// <summary>
    /// П1: A/A-имитация, 2000 прогонов, α = 5 % — ложных остановок не больше 5 % (было 13,8 % по средним и 22,05 % по
    /// конверсиям). Прогрев 30 наблюдений, несмещённая дисперсия, для конверсий — по объединённой доле.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SequentialTest_AaFalsePositives_AreWithinAlpha(bool conversions)
    {
        var random = new Random(conversions ? 12 : 11);
        int falseStops = 0;
        const int runs = 2000, n = 300;

        for (int run = 0; run < runs; run++)
        {
            var control = new Vector(n);
            var treatment = new Vector(n);
            for (int i = 0; i < n; i++)
            {
                control[i] = conversions ? (random.NextDouble() < 0.1 ? 1 : 0) : AI.Statistics.RandomEngine.NextGaussian(random);
                treatment[i] = conversions ? (random.NextDouble() < 0.1 ? 1 : 0) : AI.Statistics.RandomEngine.NextGaussian(random);
            }

            if (AI.Economics.Experiments.SequentialTest.Run(control, treatment, tau: conversions ? 0.05 : 0.2).StoppingPoint > 0)
                falseStops++;
        }

        Assert.True(falseStops <= runs * 0.05, $"ложных остановок {falseStops} из {runs}");
    }

    /// <summary>П3: MA(2) с θ = (1,0; 0,5) — оценка как у statsmodels (0,9896; 0,5193), было (0,7495; 0,2505).</summary>
    [Fact]
    public void ArimaAutoFit_ChoosesDifferenceByKpss_LikePmdarimaNdiffs()
    {
        // pmdarima ndiffs(test="kpss") — стационарный MA(2) θ = (1; 0,5): d = 0 (прежде по ρ₁ > 0,525 выбиралось d = 1,
        // модель ARIMA(2,1,2)); случайное блуждание — d = 1
        using JsonDocument golden = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "arima_ma2_pos.json")));
        var ma2 = new Vector([.. golden.RootElement.GetProperty("series").EnumerateArray().Select(v => v.GetDouble())]);

        ForecastResult fit = Arima.AutoFit(ma2, horizon: 4);
        Assert.Matches(@"ARIMA\(\d+,0,\d+\)", fit.Model);

        var random = new Random(3);
        var walk = new Vector(300);
        for (int t = 1; t < 300; t++) walk[t] = walk[t - 1] + random.NextDouble() - 0.5;
        Assert.Matches(@"ARIMA\(\d+,1,\d+\)", Arima.AutoFit(walk, horizon: 4).Model);
    }

    [Fact]
    public void Arima_Ma2_IsEstimatedInsideInvertibilityRegion()
    {
        using JsonDocument golden = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "arima_ma2_pos.json")));
        double[] series = [.. golden.RootElement.GetProperty("series").EnumerateArray().Select(v => v.GetDouble())];

        ForecastResult result = new Arima().Fit(new Vector(series), new ArimaOrder { P = 0, D = 0, Q = 2 }, horizon: 1);

        Assert.Equal(0.9896, result.Parameters["ma1"], 0.002);
        Assert.Equal(0.5193, result.Parameters["ma2"], 0.002);
    }
}
