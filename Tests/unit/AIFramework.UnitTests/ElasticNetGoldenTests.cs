using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.ML.Regression;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Регуляризация L1/L2 (волна 7, реестр № 75): один канон в ядре — <see cref="ElasticNet"/>, сверка со sklearn
/// (Golden/elastic_net.json из Tools/MathGolden/export_elastic_net_golden.py).
/// </summary>
public sealed class ElasticNetGoldenTests
{
    private static readonly JsonElement Golden =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "elastic_net.json"))).RootElement;

    private static double[] Row(JsonElement e) => [.. e.EnumerateArray().Select(v => v.GetDouble())];

    private static Vector[] Rows() => [.. Golden.GetProperty("x").EnumerateArray().Select(r => new Vector(Row(r)))];

    /// <summary>Коэффициенты и свободный член совпадают со sklearn ElasticNet от гребня (ρ = 0) до лассо (ρ = 1).</summary>
    [Fact]
    public void Fit_MatchesSklearn()
    {
        Matrix x = Matrix.FromVectorsAsRows(Rows());
        var y = new Vector(Row(Golden.GetProperty("y")));

        foreach (JsonElement c in Golden.GetProperty("cases").EnumerateArray())
        {
            ElasticNetFit fit = ElasticNet.Fit(x, y, c.GetProperty("alpha").GetDouble(), c.GetProperty("l1_ratio").GetDouble(), tolerance: 1e-12, maxIterations: 100000);
            double[] expected = Row(c.GetProperty("coef"));

            Assert.True(fit.Converged);
            for (int j = 0; j < expected.Length; j++)
                Assert.True(Math.Abs(fit.Coefficients[j] - expected[j]) < 1e-7, $"α={c.GetProperty("alpha")}, ρ={c.GetProperty("l1_ratio")}, w[{j}]: {fit.Coefficients[j]} против {expected[j]}");
            Assert.Equal(c.GetProperty("intercept").GetDouble(), fit.Intercept, 6);
        }
    }

    /// <summary>
    /// Ошибка знака L1 (была в двух местах): к производной прибавлялась константа l1 вместо l1·sign(w) — отрицательный
    /// вес под штрафом L1 рос по модулю. Субградиент канона тянет вес к нулю с обеих сторон.
    /// </summary>
    [Fact]
    public void PenaltySubgradient_PullsTowardZero()
    {
        Vector g = ElasticNet.PenaltySubgradient(new Vector(-2.0, 0.0, 3.0), l1: 0.5, l2: 0.1);

        Assert.Equal(-0.5 - 0.2, g[0], 12);
        Assert.Equal(0.0, g[1], 12);
        Assert.Equal(0.5 + 0.3, g[2], 12);
    }

#pragma warning disable CS0618 // тест адаптера
    /// <summary>
    /// Прежний <c>TrainGrad</c> — адаптер на канон: та же цель Σ½(ŷ − y)² + l1‖w‖₁ + ½l2‖w‖², α = (l1 + l2)/n,
    /// ρ = l1/(l1 + l2); результат равен <see cref="MultipleRegression.TrainElasticNet"/> и не зависит от epoch и lr.
    /// </summary>
    [Fact]
    public void TrainGrad_IsAdapterOverElasticNet()
    {
        Vector[] x = Rows();
        var y = new Vector(Row(Golden.GetProperty("y")));
        var old = new MultipleRegression();
        var canon = new MultipleRegression();

        old.TrainGrad(x, y, epoch: 3, lr: 0.5, l1: 8.0, l2: 8.0);
        canon.TrainElasticNet(x, y, alpha: 16.0 / x.Length, l1Ratio: 0.5);

        for (int i = 0; i < 5; i++)
            Assert.Equal(canon.Predict(x[i]), old.Predict(x[i]), 12);

        // α = 0,1, ρ = 0,5 — первый случай эталона: прогноз в точке = b + x·w sklearn
        JsonElement c = Golden.GetProperty("cases")[0];
        double[] w = Row(c.GetProperty("coef"));
        double expected = c.GetProperty("intercept").GetDouble() + x[0].ToArray().Zip(w, (a, b) => a * b).Sum();
        var model = new MultipleRegression();
        model.TrainElasticNet(x, y, alpha: 0.1, l1Ratio: 0.5);
        Assert.Equal(expected, model.Predict(x[0]), 5);
    }
#pragma warning restore CS0618
}
