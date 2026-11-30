using System.Text.Json;
using AI.SignalProcessing;
using Xunit;

namespace AIFramework.UnitTests.Dsp;

/// <summary>
/// Окна ядра против scipy.signal.windows: длины 1, 8, 9, 64, симметричные и периодические.
/// </summary>
public sealed class WindowFunctionsTests
{
    public static TheoryData<string> Names => ["hann", "hamming", "hamming054", "blackman", "flattop", "triangular", "gaussian", "kaiser5", "bartlett_hann", "lanczos", "kbd"];

    [Theory]
    [MemberData(nameof(Names))]
    public void Window_MatchesScipy(string name)
    {
        int checkedCases = 0;

        foreach (JsonElement c in DspGolden.Primitives.GetProperty("windows").EnumerateArray())
        {
            if (c.GetProperty("name").GetString() != name) continue;

            int n = c.GetProperty("n").GetInt32();
            bool periodic = c.GetProperty("periodic").GetBoolean();
            double[] expected = c.GetProperty("w").Doubles();
            double[] actual = Build(name, n, periodic);

            Assert.Equal(expected.Length, actual.Length);

            for (int i = 0; i < n; i++)
                Assert.True(Math.Abs(expected[i] - actual[i]) <= 1e-14, $"{name} n={n} periodic={periodic} [{i}]: {actual[i]} против {expected[i]}");

            checkedCases++;
        }

        Assert.True(checkedCases > 0);
    }

    [Fact]
    public void PeriodicHann_HalfOverlapSumsToConstant()
    {
        double[] w = WindowFunctions.Hann(64, periodic: true);

        for (int i = 0; i < 32; i++)
            Assert.Equal(1.0, w[i] + w[i + 32], 14);
    }

    [Fact]
    public void Hamming_IsOptimalCoefficients()
    {
        double[] w = WindowFunctions.Hamming(9);

        Assert.Equal(0.53836 - 0.46164, w[0], 15);
        Assert.Equal(1.0, w[4], 15);
    }

    [Fact]
    public void BadArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowFunctions.Hann(-1));
        Assert.Throws<ArgumentException>(() => WindowFunctions.KaiserBesselDerived(9, 4));
        Assert.Throws<ArgumentException>(() => WindowFunctions.ByName("nope", 8));
        Assert.Empty(WindowFunctions.Blackman(0));
    }

    private static double[] Build(string name, int n, bool periodic) => name switch
    {
        "hann" => WindowFunctions.Hann(n, periodic),
        "hamming" => WindowFunctions.Hamming(n, periodic),
        "hamming054" => WindowFunctions.GeneralHamming(n, 0.54, periodic),
        "blackman" => WindowFunctions.Blackman(n, periodic),
        "flattop" => WindowFunctions.FlatTop(n, periodic),
        "triangular" => WindowFunctions.Triangular(n, periodic),
        "gaussian" => WindowFunctions.Gaussian(n, n > 1 ? 0.2 * (n - 1) : 1.0, periodic),
        "kaiser5" => WindowFunctions.Kaiser(n, 5.0, periodic),
        "bartlett_hann" => WindowFunctions.BartlettHann(n, periodic),
        "lanczos" => WindowFunctions.Lanczos(n, periodic),
        "kbd" => WindowFunctions.KaiserBesselDerived(n, Math.PI * 4.0),
        _ => throw new ArgumentException(name),
    };
}
