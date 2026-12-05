using System;
using System.Linq;
using AI.ML.NeuralNetworks.V2;
using AI.ML.NeuralNetworks.V2.Nn;
using Xunit;

namespace NNW.V2.Tests;

/// <summary>
/// Смещение Linear, Conv2d и ConvTranspose2d (реестр № 76): одно правило <see cref="Init.BiasUniform_"/>,
/// U(−1/√fan_in, 1/√fan_in) с fan_in из веса, — вместо трёх ручных подсчётов fan_in.
/// fan_in сверен с <c>torch.nn.init._calculate_fan_in_and_fan_out</c> (torch 2.10): 7, 18 и 27.
/// </summary>
public class BiasInitTests
{
    private static float[] Values(Tensor t) => t.AsReadOnlySpan<float>().ToArray();

    /// <summary>
    /// С тем же генератором слой даёт ровно те же числа, что вес по Каймингу и затем смещение U(−b, b) с b из PyTorch:
    /// перенос правила в Init не изменил ни одного значения.
    /// </summary>
    [Theory]
    [InlineData("linear", 7, 3, 1, 1, 7)]
    [InlineData("conv", 4, 6, 3, 2, 18)]
    [InlineData("convT", 4, 6, 3, 2, 27)]
    public void Bias_FollowsPyTorchRule(string kind, int input, int output, int kernel, int groups, int torchFanIn)
    {
        const int seed = 76;
        Parameter bias = kind switch
        {
            "linear" => new Linear(input, output, rng: new Random(seed)).Bias,
            "conv" => new Conv2d(input, output, kernel, groups: groups, rng: new Random(seed)).Bias,
            _ => new ConvTranspose2d(input, output, kernel, groups: groups, rng: new Random(seed)).Bias,
        };

        Shape weightShape = kind switch
        {
            "linear" => new Shape(output, input),
            "conv" => new Shape(output, input / groups, kernel, kernel),
            _ => new Shape(input, output / groups, kernel, kernel),
        };

        var rng = new Random(seed);
        var w = Tensor.Empty(weightShape);
        Init.KaimingUniform_(w, a: MathF.Sqrt(5f), rng: rng, groups: groups);
        Assert.Equal(torchFanIn, Init.CalcFanInOut(w).fanIn);

        float bound = 1f / MathF.Sqrt(torchFanIn);
        float[] expected = Values(Init.Uniform_(Tensor.Empty(new Shape(output)), -bound, bound, rng));
        float[] actual = Values(bias.Tensor);

        Assert.Equal(expected, actual);
        Assert.All(actual, v => Assert.InRange(v, -bound, bound));
    }
}
