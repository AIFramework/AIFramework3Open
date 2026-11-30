using System.Text.Json;
using AI.Econometrics;
using Xunit;

namespace AI.Economics.UnitTests;

/// <summary>
/// Регрессия Кокса AI.Econometrics против statsmodels PHReg (ties="breslow"): коэффициенты, стандартные ошибки,
/// частичное правдоподобие, базовый риск Бреслоу и индекс Харрелла (Tools/MathGolden/export_survival_golden.py).
/// </summary>
public sealed class CoxRegressionGoldenTests
{
    [Fact]
    public void Cox_MatchesStatsmodelsPhReg()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "survival.json")));
        JsonElement g = doc.RootElement, cox = g.GetProperty("cox");

        double[] time = [.. g.GetProperty("time").EnumerateArray().Select(v => v.GetDouble())];
        bool[] observed = [.. g.GetProperty("event").EnumerateArray().Select(v => v.GetBoolean())];
        double[][] rows = [.. cox.GetProperty("x").EnumerateArray().Select(r => r.EnumerateArray().Select(v => v.GetDouble()).ToArray())];
        var x = new double[rows.Length, rows[0].Length];
        for (int i = 0; i < rows.Length; i++)
            for (int j = 0; j < rows[i].Length; j++) x[i, j] = rows[i][j];

        CoxFit fit = CoxRegression.Fit(x, time, observed);
        double[] beta = [.. cox.GetProperty("beta").EnumerateArray().Select(v => v.GetDouble())];
        double[] se = [.. cox.GetProperty("se").EnumerateArray().Select(v => v.GetDouble())];
        double[] h0 = [.. cox.GetProperty("baseline").EnumerateArray().Select(v => v.GetDouble())];

        for (int j = 0; j < beta.Length; j++)
        {
            Assert.Equal(beta[j], fit.Beta[j], 12);
            Assert.Equal(se[j], fit.StandardError(j), 12);
        }

        Assert.Equal(cox.GetProperty("llf").GetDouble(), fit.LogPartialLikelihood, 10);
        Assert.Equal(cox.GetProperty("concordance").GetDouble(), fit.ConcordanceIndex, 12);
        Assert.Equal(h0.Length, fit.BaselineCumulativeHazard.Length);
        for (int i = 0; i < h0.Length; i++) Assert.Equal(h0[i], fit.BaselineCumulativeHazard[i], 12);
    }
}
