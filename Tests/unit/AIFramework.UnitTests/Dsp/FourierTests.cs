using System.Numerics;
using System.Text.Json;
using AI.SignalProcessing;
using Xunit;

namespace AIFramework.UnitTests.Dsp;

/// <summary>
/// ДПФ ядра против numpy.fft: длины 1…2310, в том числе простые (Блюстейн) и смешанное основание 2·3·5·7·11.
/// Допуск — относительно нормы спектра.
/// </summary>
public sealed class FourierTests
{
    public static TheoryData<int> Lengths => [1, 2, 3, 5, 7, 8, 12, 31, 37, 64, 1000, 1009, 1024, 2310];

    [Theory]
    [MemberData(nameof(Lengths))]
    public void Complex_MatchesNumpy(int n)
    {
        JsonElement c = Case(n);
        Complex[] x = Join(c.GetProperty("re").Doubles(), c.GetProperty("im").Doubles());
        Complex[] expected = Join(c.GetProperty("X_re").Doubles(), c.GetProperty("X_im").Doubles());

        AssertClose(expected, Fourier.Forward(x), 1e-13);
        AssertClose(x, Fourier.Inverse(Fourier.Forward(x)), 1e-13);
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void Real_MatchesNumpyRfft(int n)
    {
        JsonElement c = Case(n);
        double[] x = c.GetProperty("re").Doubles();
        Complex[] expected = Join(c.GetProperty("R_re").Doubles(), c.GetProperty("R_im").Doubles());

        AssertClose(expected, Fourier.ForwardRealHalf(x), 1e-13);

        double[] back = Fourier.InverseRealHalf(Fourier.ForwardRealHalf(x), n);
        AssertClose(Join(x, new double[n]), Join(back, new double[n]), 1e-13);

        Complex[] full = Join(c.GetProperty("X_re").Doubles(), c.GetProperty("X_im").Doubles());
        Assert.Equal(n, Fourier.ForwardReal(x).Length);
        _ = full;
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1009)]
    [InlineData(7)]
    public void RealPair_EqualsTwoTransforms(int n)
    {
        JsonElement c = Case(n);
        double[] x = c.GetProperty("re").Doubles(), y = c.GetProperty("im").Doubles();
        (Complex[] fx, Complex[] fy) = Fourier.ForwardRealPair(x, y);

        AssertClose(Fourier.ForwardReal(x), fx, 1e-13);
        AssertClose(Fourier.ForwardReal(y), fy, 1e-13);

        Complex[][] batch = Fourier.ForwardRealBatch([x, y, x]);
        AssertClose(fx, batch[0], 1e-13);
        AssertClose(fy, batch[1], 1e-13);
        AssertClose(fx, batch[2], 1e-13);
    }

    [Fact]
    public void Float_SameCodeAsDouble()
    {
        JsonElement c = Case(1009);
        float[] re = Array.ConvertAll(c.GetProperty("re").Doubles(), v => (float)v);
        float[] im = Array.ConvertAll(c.GetProperty("im").Doubles(), v => (float)v);
        Fourier.Transform<float>(re, im);
        Complex[] expected = Join(c.GetProperty("X_re").Doubles(), c.GetProperty("X_im").Doubles());

        AssertClose(expected, Join(Array.ConvertAll(re, v => (double)v), Array.ConvertAll(im, v => (double)v)), 1e-5);
    }

    [Fact]
    public void TwoDimensional_MatchesNumpyFft2()
    {
        foreach (JsonElement c in DspGolden.Primitives.GetProperty("fft2").EnumerateArray())
        {
            int rows = c.GetProperty("rows").GetInt32(), cols = c.GetProperty("cols").GetInt32();
            double[] a = c.GetProperty("a").Doubles();
            var m = new double[rows, cols];

            for (int r = 0; r < rows; r++)
                for (int k = 0; k < cols; k++) m[r, k] = a[(r * cols) + k];

            Complex[,] f = Fourier.Forward2D(m);
            Complex[] flat = new Complex[rows * cols];

            for (int r = 0; r < rows; r++)
                for (int k = 0; k < cols; k++) flat[(r * cols) + k] = f[r, k];

            AssertClose(Join(c.GetProperty("F_re").Doubles(), c.GetProperty("F_im").Doubles()), flat, 1e-13);

            Complex[,] back = Fourier.Inverse2D(f);
            Assert.Equal(m[rows - 1, cols - 1], back[rows - 1, cols - 1].Real, 12);
        }
    }

    [Fact]
    public void Frequencies_AreNumpyFftfreq()
    {
        Assert.Equal([0, 1, 2, -2, -1], Fourier.Frequencies(5, 5));
        Assert.Equal([0, 1, 2, -3, -2, -1], Fourier.Frequencies(6, 6));
        Assert.Equal([0, 1, 2, 3], Fourier.HalfFrequencies(6, 6));
    }

    [Fact]
    public void ExplicitLength_PadsOrTruncates()
    {
        Complex[] x = [1, 2, 3];
        Assert.Equal(new Complex(6, 0), Fourier.Forward(x, 5)[0]);
        Assert.Equal(new Complex(3, 0), Fourier.Forward(x, 2)[0]);
    }

    private static JsonElement Case(int n) =>
        DspGolden.Primitives.GetProperty("fft").EnumerateArray().First(c => c.GetProperty("n").GetInt32() == n);

    private static Complex[] Join(double[] re, double[] im) => [.. re.Select((r, i) => new Complex(r, im[i]))];

    private static void AssertClose(Complex[] expected, Complex[] actual, double relative)
    {
        Assert.Equal(expected.Length, actual.Length);
        double norm = Math.Max(1, expected.Max(v => v.Magnitude));
        double worst = expected.Select((e, i) => (e - actual[i]).Magnitude).DefaultIfEmpty(0).Max();

        Assert.True(worst <= relative * norm, $"расхождение {worst:E3} при норме {norm:E3}");
    }
}

/// <summary>Потребители ДПФ после перехода на канон: двумерный спектр матрицы, амплитудный спектр графиков, Уэлч.</summary>
public sealed class FourierConsumersTests
{
    [Fact]
    public void MatrixFFT_IsNotTransposed_AndHonestForAnySize()
    {
        var m = new AI.DataStructs.Algebraic.Matrix(3, 5);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 5; j++) m[i, j] = (i * 7) + (j * j) + 1;

        var raw = new double[3, 5];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 5; j++) raw[i, j] = m[i, j];

        Complex[,] expected = Fourier.Forward2D(raw);
        var actual = AI.DataStructs.WithComplexElements.ComplexMatrix.MatrixFFT(m);

        Assert.Equal(3, actual.Height);
        Assert.Equal(5, actual.Width);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 5; j++) Assert.True((expected[i, j] - actual[i, j]).Magnitude < 1e-12);

        var back = AI.DataStructs.WithComplexElements.ComplexMatrix.MatrixIFFT(actual);
        Assert.Equal(m[2, 4], back[2, 4].Real, 12);
    }

    [Fact]
    public void AmplitudeSpectrum_SineOfAmplitudeOne_PeaksAtItsFrequencyWithHeightOne()
    {
        const int n = 1000;
        const double fs = 1000;
        var t = new AI.DataStructs.Algebraic.Vector(n);
        var y = new AI.DataStructs.Algebraic.Vector(n);
        for (int i = 0; i < n; i++)
        {
            t[i] = i / fs;
            y[i] = Math.Sin(2 * Math.PI * 64 * t[i]);
        }

        (AI.DataStructs.Algebraic.Vector f, AI.DataStructs.Algebraic.Vector a) = AI.DSP.Analyse.AmplitudeSpectrum.Compute(t, y);
        int peak = Array.IndexOf(a.ToArray(), a.ToArray().Max());

        Assert.Equal(64.0, f[peak], 10);
        Assert.Equal(1.0, a[peak], 10);
    }

    [Fact]
    public void Welch_AcceptsWindowOfAnyLength()
    {
        var x = new AI.DataStructs.Algebraic.Vector(3000);
        for (int i = 0; i < x.Count; i++) x[i] = Math.Sin(0.3 * i);

        var psd = AI.DSP.Analyse.Welch.WelchRun(x, 300, 0.5, WindowFunctions.Hann(300, periodic: true));

        Assert.Equal(300, psd.Count);
    }
    [Fact]
    public void FilterLow_CutsAtRequestedFrequency_ForLengthNotPowerOfTwo()
    {
        const int n = 3000, fs = 8000;
        var pass = new AI.DataStructs.Algebraic.Vector(n);
        var stop = new AI.DataStructs.Algebraic.Vector(n);
        for (int i = 0; i < n; i++)
        {
            pass[i] = Math.Sin(2 * Math.PI * 400 * i / fs);   // бин 150
            stop[i] = Math.Sin(2 * Math.PI * 600 * i / fs);   // бин 225
        }

        var p = AI.DSP.DSPCore.Filters.FilterLow(pass, 500, fs);
        var q = AI.DSP.DSPCore.Filters.FilterLow(stop, 500, fs);

        Assert.True(Math.Abs(p.ToArray().Max() - 1) < 1e-9, $"полоса пропускания: {p.ToArray().Max()}");
        Assert.True(q.ToArray().Max() < 1e-9, $"полоса задерживания: {q.ToArray().Max()}");
    }
}
