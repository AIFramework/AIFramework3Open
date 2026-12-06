using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.DSP.DSPCore;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Квадратурная демодуляция <see cref="FastHilbert"/> (волна 7): ФНЧ — канон IirDesign + FilterZeroPhase вместо
/// устаревшей АЧХ Баттерворта через БПФ (последнее обращение к [Obsolete] вне адаптеров). Эталон —
/// Golden/iq_demod.json из Tools/MathGolden/export_iq_demod_golden.py (scipy butter + sosfiltfilt; причинный режим — sosfilt).
/// </summary>
public sealed class IqDemodGoldenTests
{
    private static readonly JsonElement Golden =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "iq_demod.json"))).RootElement;

    private static Vector Row(string name) => new([.. Golden.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())]);

    [Fact]
    public void IqAndEnvelope_MatchScipy()
    {
        Vector x = Row("x");
        double fd = Golden.GetProperty("fd").GetDouble(), f0 = Golden.GetProperty("f0").GetDouble();

        Tuple<Vector, Vector> iq = FastHilbert.IQ(x, fd, f0);
        Vector envelope = FastHilbert.EnvelopeIQ(x, fd, f0);
        Vector i = Row("i"), q = Row("q"), expected = Row("envelope");

        for (int k = 0; k < x.Count; k++)
        {
            Assert.Equal(i[k], iq.Item1[k], 9);
            Assert.Equal(q[k], iq.Item2[k], 9);
            Assert.Equal(expected[k], envelope[k], 9);
        }
    }

    /// <summary>Причинный режим (приемник SignalLabs): Баттерворт 7-го порядка, срез f0/4 — scipy sosfilt.</summary>
    [Fact]
    public void CausalIq_MatchesScipySosfilt()
    {
        Vector x = Row("x");
        double fd = Golden.GetProperty("fd").GetDouble(), f0 = Golden.GetProperty("f0").GetDouble();
        JsonElement causal = Golden.GetProperty("causal");
        Vector Col(string name) => new([.. causal.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())]);

        Tuple<Vector, Vector> iq = FastHilbert.IQ(x, fd, f0, causal.GetProperty("order").GetInt32(), causal.GetProperty("cutoff").GetDouble(), IqFiltering.Causal);
        Vector i = Col("i"), q = Col("q");

        for (int k = 0; k < x.Count; k++)
        {
            Assert.Equal(i[k], iq.Item1[k], 9);
            Assert.Equal(q[k], iq.Item2[k], 9);
        }
    }

    /// <summary>Несущая на частоте Найквиста и выше — отказ, а не молчаливый результат.</summary>
    [Fact]
    public void CarrierAboveNyquist_Throws() =>
        Assert.ThrowsAny<ArgumentException>(() => FastHilbert.EnvelopeIQ(new Vector(16), 100, 60));
}
