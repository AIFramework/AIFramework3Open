using AI.Script.Hosting;
using Xunit;

namespace AI.Script.UnitTests;

/// <summary>
/// cv.filter — честная свёртка (ядро переворачивается, центр на пикселе), край по умолчанию — reflect, как
/// scipy.ndimage.convolve; dsp.correlate — порядок лагов numpy.correlate.
/// </summary>
public sealed class FilterConvolutionTests
{
    private static RunResult RunVision(string source)
    {
        RunResult result = Script.RunWith(Script.FullHost(), source, new RunOptions { Sandbox = new MemorySandbox() });
        Assert.True(result.Success, Script.Report(result));
        return result;
    }

    [Fact]
    public void CvFilter_ImpulseGivesKernelInPlace()
    {
        RunResult result = RunVision("""
            let img = mat.of([<0, 0, 0, 0, 0>, <0, 0, 0, 0, 0>, <0, 0, 1, 0, 0>, <0, 0, 0, 0, 0>, <0, 0, 0, 0, 0>])
            let r = cv.filter(img, kernel: mat.of([<1, 2, 3>, <4, 5, 6>, <7, 8, 9>]))
            emit top_left = r[1, 1]
            emit bottom_right = r[3, 3]
            emit corner = r[0, 0]
            """);

        Assert.Equal(1.0, result.Emitted["top_left"]);
        Assert.Equal(9.0, result.Emitted["bottom_right"]);
        Assert.Equal(0.0, result.Emitted["corner"]);
    }

    [Fact]
    public void CvFilter_EdgeModesMatchNdimage()
    {
        RunResult result = RunVision("""
            let ramp = mat.of([<1, 2, 3, 4>, <5, 6, 7, 8>, <9, 10, 11, 12>])
            let k = mat.of([<1, 2, 3>, <4, 5, 6>, <7, 8, 9>])
            emit reflect = cv.filter(ramp, kernel: k)[0, 0]
            emit zero = cv.filter(ramp, kernel: k, edge: "constant")[0, 0]
            """);

        Assert.Equal(81.0, result.Emitted["reflect"]);   // scipy.ndimage.convolve(mode="reflect")
        Assert.Equal(29.0, result.Emitted["zero"]);      // mode="constant"
    }

    [Fact]
    public void DspCorrelate_UsesNumpyLagOrder()
    {
        RunResult result = Script.RunOk("""
            let c = dsp.correlate(<1, 2, 3>, <0, 1, 0>)
            emit first = c[0]
            emit last = c[4]
            """);

        // numpy.correlate([-1, 0, 1], [-1/3, 2/3, -1/3], "full") = [1/3, -2/3, 0, 2/3, -1/3]
        Assert.Equal(1.0 / 3, (double)result.Emitted["first"]!, 12);
        Assert.Equal(-1.0 / 3, (double)result.Emitted["last"]!, 12);
    }
}
