using System.Numerics;
using System.Text.Json;
using AI.SignalProcessing;
using Xunit;

namespace AIFramework.UnitTests.Dsp;

/// <summary>
/// Свёртка и корреляция ядра против scipy.signal (full, same, valid; прямой путь и через ДПФ) и scipy.ndimage
/// (все режимы края, нечётное, чётное и большое ядро).
/// </summary>
public sealed class ConvolverTests
{
    private static JsonElement G => DspGolden.Primitives.GetProperty("conv");

    [Fact]
    public void OneDimensional_MatchesScipy()
    {
        foreach (JsonElement c in G.GetProperty("one").EnumerateArray())
        {
            double[] x = c.GetProperty("x").Doubles(), h = c.GetProperty("h").Doubles();

            foreach ((string name, ConvolutionMode mode) in new[] { ("full", ConvolutionMode.Full), ("same", ConvolutionMode.Same), ("valid", ConvolutionMode.Valid) })
            {
                Close(c.GetProperty("conv_" + name).Doubles(), Convolver.Convolve(x, h, mode), $"conv {x.Length}×{h.Length} {name}");
                Close(c.GetProperty("corr_" + name).Doubles(), Convolver.Correlate(x, h, mode), $"corr {x.Length}×{h.Length} {name}");
            }
        }
    }

    [Fact]
    public void ComplexCorrelation_ConjugatesSecond()
    {
        JsonElement c = G.GetProperty("complex");
        Complex[] x = Join(c, "x"), y = Join(c, "y"), z = Join(c, "z");
        Complex[] actual = Convolver.Correlate(x, y);

        Assert.Equal(z.Length, actual.Length);
        for (int i = 0; i < z.Length; i++) Assert.True((z[i] - actual[i]).Magnitude < 1e-12, $"[{i}]");
    }

    [Fact]
    public void LargePair_FftPathEqualsDirectSum()
    {
        var rng = new Random(5);
        double[] x = [.. Enumerable.Range(0, 4000).Select(_ => rng.NextDouble() - 0.5)];
        double[] h = [.. Enumerable.Range(0, 1500).Select(_ => rng.NextDouble() - 0.5)];
        var expected = new double[x.Length + h.Length - 1];

        for (int k = 0; k < h.Length; k++)
            for (int i = 0; i < x.Length; i++) expected[i + k] += h[k] * x[i];

        Close(expected, Convolver.Convolve(x, h), "4000×1500");
    }

    [Fact]
    public void Circular_EqualsWrappedLinear()
    {
        double[] x = [1, 2, 3, 4, 5], h = [1, -1, 2];
        double[] full = Convolver.Convolve(x, h);
        double[] circ = Convolver.ConvolveCircular(x, h);

        for (int i = 0; i < 5; i++)
            Assert.Equal(full[i] + (i + 5 < full.Length ? full[i + 5] : 0), circ[i], 12);
    }

    [Fact]
    public void TwoDimensional_MatchesNdimage()
    {
        int hgt = G.GetProperty("h").GetInt32(), wid = G.GetProperty("w").GetInt32();
        double[,] img = To2D(G.GetProperty("image").Doubles(), hgt, wid);

        foreach (JsonElement c in G.GetProperty("two").EnumerateArray())
        {
            int kh = c.GetProperty("kh").GetInt32(), kw = c.GetProperty("kw").GetInt32();
            double[,] k = To2D(c.GetProperty("k").Doubles(), kh, kw);
            BoundaryMode mode = Enum.Parse<BoundaryMode>(c.GetProperty("mode").GetString()!, ignoreCase: true);
            string what = $"{c.GetProperty("kernel").GetString()} {mode}";

            Close(c.GetProperty("corr").Doubles(), Flat(Convolver.Correlate2D(img, k, mode)), "corr " + what);
            Close(c.GetProperty("conv").Doubles(), Flat(Convolver.Convolve2D(img, k, mode)), "conv " + what);
        }
    }

    [Fact]
    public void Separable_IsTwoOneDimensionalPasses()
    {
        int hgt = G.GetProperty("h").GetInt32(), wid = G.GetProperty("w").GetInt32();
        double[,] img = To2D(G.GetProperty("image").Doubles(), hgt, wid);
        double[,] sep = Convolver.ConvolveSeparable(img, G.GetProperty("sep_col").Doubles(), G.GetProperty("sep_row").Doubles());

        Close(G.GetProperty("sep").Doubles(), Flat(sep), "separable");
    }

    private static void Close(double[] expected, double[] actual, string what)
    {
        Assert.True(expected.Length == actual.Length, $"{what}: длина {actual.Length} против {expected.Length}");
        double norm = Math.Max(1, expected.Select(Math.Abs).DefaultIfEmpty(0).Max());

        for (int i = 0; i < expected.Length; i++)
            Assert.True(Math.Abs(expected[i] - actual[i]) <= 1e-11 * norm, $"{what} [{i}]: {actual[i]} против {expected[i]}");
    }

    private static Complex[] Join(JsonElement c, string p)
    {
        double[] re = c.GetProperty(p + "_re").Doubles(), im = c.GetProperty(p + "_im").Doubles();
        return [.. re.Select((r, i) => new Complex(r, im[i]))];
    }

    private static double[,] To2D(double[] flat, int h, int w)
    {
        var m = new double[h, w];
        for (int i = 0; i < h; i++)
            for (int j = 0; j < w; j++) m[i, j] = flat[(i * w) + j];
        return m;
    }

    private static double[] Flat(double[,] m) => [.. m.Cast<double>()];
}
