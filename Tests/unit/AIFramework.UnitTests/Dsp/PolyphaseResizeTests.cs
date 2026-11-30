using AI.DSP.Multirate;
using Xunit;
using Xunit.Abstractions;

namespace AIFramework.UnitTests.Dsp;

/// <summary>Изменение размера полифазным ресемплером: без муара при уменьшении, центры как у PIL, края без потемнения.</summary>
public sealed class PolyphaseResizeTests(ITestOutputHelper output)
{
    [Fact]
    public void Stripes2px_63To21_AverageWithoutMoire()
    {
        // Полосы по 2 пикселя 14 / 241: среднее 127,5; Skia без сглаживания давала 14 и 241
        double[] x = [.. Enumerable.Range(0, 63).Select(i => (i / 2) % 2 == 0 ? 14.0 : 241.0)];
        double[] y = PolyphaseResize.Resize(x, 21);
        output.WriteLine(string.Join(" ", y.Select(v => v.ToString("F2"))));

        // Вдали от края — 127,3…127,7 (PIL BICUBIC: 120,5…134,5; LANCZOS: 126,5…128,6). Первые три отсчёта несут
        // отражённую за краем полосу двойной ширины — это содержимое, а не муар
        Assert.Equal(21, y.Length);
        Assert.All(y[3..], v => Assert.InRange(v, 127.5 - 0.5, 127.5 + 0.5));
    }

    [Fact]
    public void Constant_StaysConstant_AnySize()
    {
        var img = new double[17, 23];
        for (int i = 0; i < 17; i++) for (int j = 0; j < 23; j++) img[i, j] = 100;

        foreach ((int h, int w) in new[] { (5, 7), (17, 23), (40, 51), (3, 2) })
        {
            double[,] r = PolyphaseResize.Resize(img, h, w);
            foreach (double v in r) Assert.Equal(100, v, 9);
        }
    }

    [Fact]
    public void Ramp_DownscaleByTwo_IsPixelAreaCentred()
    {
        // Центр выходного пикселя m — точка 2m + ½ входа: у линейной рампы значение 2m + ½ (как PIL / INTER_AREA)
        double[] x = [.. Enumerable.Range(0, 64).Select(i => (double)i)];
        double[] y = PolyphaseResize.Resize(x, 32);
        output.WriteLine(string.Join(" ", y.Select(v => v.ToString("F3"))));

        for (int m = 12; m < 20; m++) Assert.Equal((2 * m) + 0.5, y[m], 6);
    }
}
