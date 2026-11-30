using System.Text.Json;
using AI.SignalProcessing;
using Xunit;

namespace AIFramework.UnitTests.Dsp;

/// <summary>ДКП ядра против scipy.fft.dct / idct: n = 1, 2, 7, 8, 64, 100, 1009; тип II (None, ortho), обратное, тип III.</summary>
public sealed class DctTests
{
    [Fact]
    public void Dct_MatchesScipy()
    {
        foreach (JsonElement c in DspGolden.Primitives.GetProperty("dct").EnumerateArray())
        {
            double[] x = c.GetProperty("x").Doubles();
            string n = "n=" + c.GetProperty("n");

            Close(c.GetProperty("dct2").Doubles(), Dct.Forward(x), "dct2 " + n);
            Close(c.GetProperty("dct2_ortho").Doubles(), Dct.Forward(x, orthonormal: true), "dct2 ortho " + n);
            Close(c.GetProperty("idct2").Doubles(), Dct.Inverse(x), "idct2 " + n);
            Close(c.GetProperty("idct2_ortho").Doubles(), Dct.Inverse(x, orthonormal: true), "idct2 ortho " + n);
            Close(c.GetProperty("dct3").Doubles(), Dct.ForwardType3(x), "dct3 " + n);
            Close(x, Dct.Inverse(Dct.Forward(x)), "восстановление " + n);
            Close(x, Dct.Inverse(Dct.Forward(x, true), true), "восстановление ortho " + n);
        }
    }

    [Fact]
    public void LegacyDct_RestoresSignal()
    {
        var x = new AI.DataStructs.Algebraic.Vector([1.0, -2, 3, 0.5, 4, -1, 2, 7]);
#pragma warning disable CS0618 // проверяется адаптер прежнего имени
        var dct = new AI.DSP.DSPCore.DCT(8, 8);
        var back = dct.InversDCTNorm(dct.DirectDCTNorm(x));
#pragma warning restore CS0618

        Close(x.ToArray(), back.ToArray(), "DCT.InversDCTNorm");
    }

    private static void Close(double[] expected, double[] actual, string what)
    {
        Assert.True(expected.Length == actual.Length, $"{what}: длина {actual.Length} против {expected.Length}");
        double norm = Math.Max(1, expected.Select(Math.Abs).DefaultIfEmpty(0).Max());

        for (int i = 0; i < expected.Length; i++)
            Assert.True(Math.Abs(expected[i] - actual[i]) <= 1e-12 * norm, $"{what} [{i}]: {actual[i]} против {expected[i]}");
    }
}
