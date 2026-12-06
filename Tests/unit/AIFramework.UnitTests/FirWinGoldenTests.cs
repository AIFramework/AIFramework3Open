using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.DSP.Decomposition;
using AI.DSP.FIR;
using AI.DSP.Multirate;
using AI.SignalProcessing;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Канон КИХ-фильтра методом окна <see cref="FirWin"/> (волна 7): эталон — Golden/firwin.json из
/// Tools/MathGolden/export_firwin_golden.py (scipy.signal.firwin). Оконный sinc KaiserFir и FiltersDecomp — через него.
/// </summary>
public sealed class FirWinGoldenTests
{
    private static readonly JsonElement Golden =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "firwin.json"))).RootElement;

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (JsonElement c in Golden.EnumerateArray())
            data.Add(c.GetProperty("name").GetString()!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Design_MatchesScipyFirwin(string name)
    {
        JsonElement c = Golden.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        int numtaps = c.GetProperty("numtaps").GetInt32();
        double[] cutoff = [.. c.GetProperty("cutoff").EnumerateArray().Select(v => v.GetDouble())];
        JsonElement w = c.GetProperty("window");
        double[] window = w.ValueKind == JsonValueKind.Array
            ? WindowFunctions.Kaiser(numtaps, w[1].GetDouble())
            : w.GetString() == "hamming"
                ? WindowFunctions.GeneralHamming(numtaps, 0.54) // scipy hamming — классический, канон Hamming — «оптимальный» 0,53836
                : WindowFunctions.ByName(w.GetString()!, numtaps);

        Vector h = FirWin.Design(numtaps, cutoff, window, c.GetProperty("pass_zero").GetBoolean(), c.GetProperty("scale").GetBoolean(), c.GetProperty("fs").GetDouble());
        double[] expected = [.. c.GetProperty("h").EnumerateArray().Select(v => v.GetDouble())];

        Assert.Equal(expected.Length, h.Count);
        for (int k = 0; k < expected.Length; k++)
            Assert.Equal(expected[k], h[k], 12);
    }

    /// <summary>Полоса пропускания у Найквиста при четном числе коэффициентов — отказ, как в scipy.</summary>
    [Fact]
    public void HighPass_EvenTaps_Throws() =>
        Assert.Throws<ArgumentException>(() => FirWin.Design(30, [0.4], "hamming", passZero: false));

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void Cutoff_OutsideOpenInterval_Throws(double cutoff) =>
        Assert.Throws<ArgumentException>(() => FirWin.Design(31, [cutoff]));

    /// <summary>ФНЧ Кайзера — тот же оконный sinc, нормированный на нуле, с усилением.</summary>
    [Fact]
    public void KaiserLowPass_IsFirWinTimesGain()
    {
        Vector kaiser = KaiserFir.LowPass(63, 0.25, 6.0, gain: 3);
        Vector canon = FirWin.Design(63, [0.25], WindowFunctions.Kaiser(63, 6.0));

        for (int k = 0; k < 63; k++)
            Assert.Equal(3 * canon[k], kaiser[k], 14);
    }

    /// <summary>Полосовой sinc FiltersDecomp — FirWin без нормировки с частотами в Гц (окно NWaves хранится во float).</summary>
    [Fact]
    public void FiltersDecompSinc_IsFirWinWithoutScale()
    {
        Vector decomp = FiltersDecomp.FIRSincImpulseResponse(20, 2, 4, 37);
        double[] window = Array.ConvertAll(WindowFunctions.Blackman(37), v => (double)(float)v);
        Vector canon = FirWin.Design(37, [2.0, 4.0], window, passZero: false, scale: false, fs: 20);

        for (int k = 0; k < 37; k++)
            Assert.Equal(canon[k], decomp[k], 14);
    }
}
