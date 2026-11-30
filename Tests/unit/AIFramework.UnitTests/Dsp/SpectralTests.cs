using System.Text.Json;
using AI.SignalProcessing;
using Xunit;

namespace AIFramework.UnitTests.Dsp;

/// <summary>Гильберт, спектрограмма, Уэлч, STFT и окно Тьюки против scipy.signal.</summary>
public sealed class SpectralTests
{
    private static JsonElement G => DspGolden.Primitives.GetProperty("spectral");

    [Fact]
    public void Hilbert_MatchesScipy_ForAnyLength()
    {
        foreach (JsonElement c in G.GetProperty("hilbert").EnumerateArray())
        {
            var a = Spectral.Analytic(c.GetProperty("x").Doubles());
            Close(c.GetProperty("re").Doubles(), [.. a.Select(v => v.Real)], "re n=" + c.GetProperty("n"));
            Close(c.GetProperty("im").Doubles(), [.. a.Select(v => v.Imaginary)], "im n=" + c.GetProperty("n"));
        }
    }

    [Fact]
    public void Spectrogram_MatchesScipyDefaults()
    {
        JsonElement s = G.GetProperty("spectrogram");
        int n = s.GetProperty("nperseg").GetInt32();
        (double[] f, double[] t, double[,] p) = Spectral.Spectrogram(G.GetProperty("x").Doubles(), G.GetProperty("fs").GetDouble(),
            WindowFunctions.Tukey(n, 0.25, periodic: true), n / 8);

        Close(s.GetProperty("f").Doubles(), f, "f");
        Close(s.GetProperty("t").Doubles(), t, "t");
        Close(s.GetProperty("S").Doubles(), [.. p.Cast<double>()], "S");
    }

    [Fact]
    public void Welch_MatchesScipy()
    {
        JsonElement w = G.GetProperty("welch");
        int n = w.GetProperty("nperseg").GetInt32();
        (double[] f, double[] p) = Spectral.Welch(G.GetProperty("x").Doubles(), G.GetProperty("fs").GetDouble(), WindowFunctions.Hann(n, periodic: true), n / 2);
        Close(w.GetProperty("f").Doubles(), f, "f");
        Close(w.GetProperty("P").Doubles(), p, "P");

        JsonElement ws = G.GetProperty("welch_spectrum");
        n = ws.GetProperty("nperseg").GetInt32();
        (_, p) = Spectral.Welch(G.GetProperty("x").Doubles(), G.GetProperty("fs").GetDouble(), WindowFunctions.Hann(n, periodic: true), n / 2,
            scaling: SpectralScaling.Spectrum);
        Close(ws.GetProperty("P").Doubles(), p, "P spectrum");
    }

    [Fact]
    public void Stft_MatchesScipyDefaults()
    {
        JsonElement s = G.GetProperty("stft");
        int n = s.GetProperty("nperseg").GetInt32();
        (double[] f, double[] t, System.Numerics.Complex[,] z) = Spectral.Stft(G.GetProperty("x").Doubles(), G.GetProperty("fs").GetDouble(),
            WindowFunctions.Hann(n, periodic: true), s.GetProperty("noverlap").GetInt32());

        Close(s.GetProperty("t").Doubles(), t, "t");
        Close(s.GetProperty("re").Doubles(), [.. z.Cast<System.Numerics.Complex>().Select(v => v.Real)], "re");
        Close(s.GetProperty("im").Doubles(), [.. z.Cast<System.Numerics.Complex>().Select(v => v.Imaginary)], "im");
        _ = f;
    }

    [Fact]
    public void Tukey_MatchesScipy()
    {
        foreach (JsonElement c in G.GetProperty("tukey").EnumerateArray())
            Close(c.GetProperty("w").Doubles(),
                WindowFunctions.Tukey(c.GetProperty("n").GetInt32(), c.GetProperty("alpha").GetDouble(), c.GetProperty("periodic").GetBoolean()),
                $"tukey {c}");
    }

    private static void Close(double[] expected, double[] actual, string what)
    {
        Assert.True(expected.Length == actual.Length, $"{what}: длина {actual.Length} против {expected.Length}");
        double norm = Math.Max(1e-300, expected.Select(Math.Abs).DefaultIfEmpty(0).Max());

        for (int i = 0; i < expected.Length; i++)
            Assert.True(Math.Abs(expected[i] - actual[i]) <= 1e-12 * Math.Max(norm, 1e-12), $"{what} [{i}]: {actual[i]} против {expected[i]}");
    }
}
