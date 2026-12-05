using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.DSP.Decomposition;
using AI.DSP.FIR;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Равноволновый КИХ (реестр № 63): канон <see cref="Remez"/> переехал из остатка NWaves в AI.DSP.FIR.
/// Эталон — Golden/remez.json из Tools/MathGolden/export_remez_golden.py (scipy.signal.remez, fs = 1).
/// </summary>
public sealed class RemezGoldenTests
{
    private static readonly JsonElement Cases =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "remez.json"))).RootElement.GetProperty("cases");

    private static double[] Row(JsonElement c, string name) => [.. c.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())];

    public static TheoryData<string> Names() => ["lowpass", "highpass", "bandpass", "bandstop"];

    [Theory]
    [MemberData(nameof(Names))]
    public void Kernel_MatchesScipy(string name)
    {
        JsonElement c = Cases.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        double[] expected = Row(c, "kernel");

        double[] kernel = new Remez(c.GetProperty("taps").GetInt32(), Row(c, "bands"), Row(c, "desired"), Row(c, "weight")).Design();

        Assert.Equal(expected.Length, kernel.Length);

        for (int k = 0; k < kernel.Length; k++)
            Assert.Equal(expected[k], kernel[k], 6);
    }

    [Fact]
    public void BandEdges_MustIncrease() =>
        Assert.Throws<ArgumentException>(() => new Remez(37, [0, 0.1, 0.2, 0.15, 0.3, 0.5], [0, 1, 0], [1, 1, 1]));

    /// <summary>Раньше верхние границы полосы передавались переставленными (4,2 перед 4) — сетка шла назад.</summary>
    [Fact]
    public void FiltersDecomp_RemezBandpass_PassesTheBand()
    {
        Vector h = FiltersDecomp.FIRRemezImpulseResponse(20, f1_stop: 2, f1_pass: 3, f2_stop: 7, f2_pass: 6, w_stop: 1, w_pass: 1, order: 61);

        double Gain(double f) => Math.Abs(Enumerable.Range(0, h.Count).Sum(k => h[k] * Math.Cos(2 * Math.PI * f / 20 * (k - (h.Count / 2)))));

        Assert.InRange(Gain(4.5), 0.9, 1.1);
        Assert.True(Gain(0.5) < 0.1);
        Assert.True(Gain(9) < 0.1);
    }
}
