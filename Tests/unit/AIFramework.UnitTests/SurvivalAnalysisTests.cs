using System.Text.Json;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Каплан — Мейер, лог-ранг и размер выборки ядра против эталонов: numpy-реализация КМ и Гринвуда (совпадает со
/// scipy.stats.ecdf), scipy.stats.logrank, формулы размера выборки на scipy.stats.norm (Tools/MathGolden/export_survival_golden.py).
/// </summary>
public sealed class SurvivalAnalysisTests
{
    private static readonly JsonElement G = Load();

    [Fact]
    public void KaplanMeier_MatchesReference()
    {
        KaplanMeierCurve c = SurvivalAnalysis.KaplanMeier(Doubles("time"), Bools("event"));
        JsonElement km = G.GetProperty("km");

        Close(km, "times", c.Times);
        Close(km, "survival", c.Survival);
        Close(km, "lower", c.Lower);
        Close(km, "upper", c.Upper);
        Close(km, "at_risk", c.AtRisk);
        Close(km, "events", c.Events);
        Assert.Equal(km.GetProperty("median").GetDouble(), c.MedianSurvivalTime);
        Assert.Equal(km.GetProperty("rmst12").GetDouble(), c.RestrictedMeanSurvival(12), 12);
        Assert.Equal(km.GetProperty("s65").GetDouble(), c.SurvivalAt(6.5), 14);
    }

    [Fact]
    public void LogRank_MatchesScipy()
    {
        int[] group = [.. G.GetProperty("group").EnumerateArray().Select(v => v.GetInt32())];
        (double chi, double p) = SurvivalAnalysis.LogRank(Doubles("time"), Bools("event"), group);

        Assert.Equal(G.GetProperty("logrank").GetProperty("chi2").GetDouble(), chi, 12);
        Assert.Equal(G.GetProperty("logrank").GetProperty("p").GetDouble(), p, 12);
    }

    [Fact]
    public void SampleSize_MatchesFormula()
    {
        Assert.Equal(G.GetProperty("power").GetProperty("prop_n").GetDouble(), PowerAnalysis.SampleSizeForProportions(0.10, 0.11));
        Assert.Equal(G.GetProperty("power").GetProperty("means_n").GetDouble(), PowerAnalysis.SampleSizeForMeans(5, 30));

        // Обратная задача: на найденном размере обнаруживается та же разница (с точностью до округления n вверх)
        double d = PowerAnalysis.MinimumDetectableDifference(0.10, PowerAnalysis.SampleSizeForProportions(0.10, 0.11));
        Assert.InRange(d, 0.00999, 0.01);
    }

    private static double[] Doubles(string name) => [.. G.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())];

    private static bool[] Bools(string name) => [.. G.GetProperty(name).EnumerateArray().Select(v => v.GetBoolean())];

    private static void Close(JsonElement e, string name, double[] actual)
    {
        double[] expected = [.. e.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())];
        Assert.Equal(expected.Length, actual.Length);

        for (int i = 0; i < expected.Length; i++)
            Assert.True(Math.Abs(expected[i] - actual[i]) <= 1e-14, $"{name}[{i}]: {actual[i]} против {expected[i]}");
    }

    private static JsonElement Load()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "survival.json")));
        return doc.RootElement.Clone();
    }
}
