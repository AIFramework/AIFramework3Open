using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AI.ML.NeuralNetworks.V2;
using AI.ML.NeuralNetworks.V2.Nn;
using AI.ML.NeuralNetworks.V2.Ops;
using AI.ML.NeuralNetworks.V2.Optim;
using Xunit;

namespace NNW.V2.Tests;

/// <summary>
/// Сверка обучения с PyTorch 2.10 на тех же входах (волна 6, Н1/Н5): траектории оптимизаторов за 10 шагов на
/// Σ cᵢθᵢ², графики шага планировщиков, GELU точная и tanh. Эталон — Tools/MathGolden/export_torch_training_golden.py
/// (float64); V2 считает во float32, отсюда допуски.
/// </summary>
public class TorchTrainingGoldenTests
{
    private static readonly JsonElement Golden = JsonDocument.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "torch_training.json"))).RootElement;

    private static double[] Doubles(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();

    [Theory]
    [InlineData("adam")]
    [InlineData("adam_amsgrad")]
    [InlineData("nadam")]
    [InlineData("radam")]
    [InlineData("sgd_dampening")]
    [InlineData("sgd_nesterov")]
    public void Optimizer_FollowsPyTorchTrajectory(string name)
    {
        float[] theta0 = Doubles(Golden.GetProperty("theta0")).Select(v => (float)v).ToArray();
        var coef = Tensor.From(Doubles(Golden.GetProperty("coef")).Select(v => (float)v).ToArray(), new Shape(theta0.Length));
        var p = new Parameter(Tensor.From(theta0, new Shape(theta0.Length)));
        var parameters = new[] { p };
        Optimizer opt = name switch
        {
            "adam" => new Adam(parameters, lr: 0.1f),
            "adam_amsgrad" => new Adam(parameters, lr: 0.1f, amsGrad: true),
            "nadam" => new Adam(parameters, lr: 0.1f, variant: AdamVariant.NAdam),
            "radam" => new Adam(parameters, lr: 0.1f, variant: AdamVariant.RAdam),
            "sgd_dampening" => new SGD(parameters, lr: 0.1f, momentum: 0.9f, dampening: 0.5f),
            "sgd_nesterov" => new SGD(parameters, lr: 0.05f, momentum: 0.9f, nesterov: true),
            _ => throw new ArgumentException(name),
        };

        JsonElement steps = Golden.GetProperty("optimizers").GetProperty(name);
        int k = 0;
        foreach (JsonElement expected in steps.EnumerateArray())
        {
            opt.ZeroGrad();
            var loss = (coef * p.Tensor * p.Tensor).Sum();
            loss.Backward();
            opt.Step();
            k++;

            double[] want = Doubles(expected);
            float[] got = p.Tensor.AsReadOnlySpan<float>().ToArray();
            for (int i = 0; i < want.Length; i++)
                Assert.True(Math.Abs(want[i] - got[i]) <= 2e-5 * Math.Max(1, Math.Abs(want[i])),
                    $"{name}, шаг {k}, θ[{i}]: PyTorch {want[i]}, V2 {got[i]}");
        }
    }

    [Theory]
    [InlineData("step")]
    [InlineData("multistep")]
    [InlineData("exponential")]
    [InlineData("cosine")]
    [InlineData("warm_restarts")]
    [InlineData("linear")]
    [InlineData("onecycle")]
    public void Scheduler_FollowsPyTorchCurve(string name)
    {
        var opt = new SGD(new[] { new Parameter(Tensor.Zeros(new Shape(1))) }, lr: 0.1f);
        LRScheduler scheduler = name switch
        {
            "step" => new StepLR(opt, 3, 0.5f),
            "multistep" => new MultiStepLR(opt, [2, 5], 0.1f),
            "exponential" => new ExponentialLR(opt, 0.9f),
            "cosine" => new CosineAnnealingLR(opt, 5),
            "warm_restarts" => new CosineAnnealingWarmRestarts(opt, 3, 2),
            "linear" => new LinearLR(opt, 1f / 3f, 1f, 4),
            "onecycle" => new OneCycleLR(opt, 0.1f, 20),
            _ => throw new ArgumentException(name),
        };

        double[] want = Doubles(Golden.GetProperty("schedulers").GetProperty(name));
        for (int k = 0; k < want.Length; k++)
        {
            if (k > 0)
                scheduler.Step();
            Assert.True(Math.Abs(want[k] - opt.LearningRate) <= 1e-7, $"{name}, эпоха {k}: PyTorch {want[k]}, V2 {opt.LearningRate}");
        }
    }

    [Fact]
    public void ReduceLROnPlateau_FollowsPyTorch()
    {
        var opt = new SGD(new[] { new Parameter(Tensor.Zeros(new Shape(1))) }, lr: 0.1f);
        var plateau = new ReduceLROnPlateau(opt, factor: 0.5f, patience: 2);
        double[] metrics = Doubles(Golden.GetProperty("plateau_metrics"));
        double[] want = Doubles(Golden.GetProperty("schedulers").GetProperty("plateau"));
        Assert.Equal(want[0], opt.LearningRate, 7);
        for (int k = 0; k < metrics.Length; k++)
        {
            plateau.Step(Convert.ToSingle(metrics[k]));
            Assert.True(Math.Abs(want[k + 1] - opt.LearningRate) <= 1e-7, $"шаг {k + 1}: PyTorch {want[k + 1]}, V2 {opt.LearningRate}");
        }
    }

    [Theory]
    [InlineData("none")]
    [InlineData("tanh")]
    public void Gelu_MatchesPyTorch(string approximate)
    {
        double[] xs = Doubles(Golden.GetProperty("gelu").GetProperty("x"));
        JsonElement mode = Golden.GetProperty("gelu").GetProperty(approximate);
        double[] wantY = Doubles(mode.GetProperty("y")), wantDy = Doubles(mode.GetProperty("dy"));

        var x = Tensor.From(xs.Select(v => (float)v).ToArray(), new Shape(xs.Length));
        x.SetRequiresGrad(true);
        var y = new GELU(approximate).Forward(x);
        y.Sum().Backward();
        float[] gotY = y.AsReadOnlySpan<float>().ToArray();
        float[] gotDy = x.Grad.AsReadOnlySpan<float>().ToArray();
        for (int i = 0; i < xs.Length; i++)
        {
            Assert.True(Math.Abs(wantY[i] - gotY[i]) <= 1e-6, $"GELU {approximate} x={xs[i]}: {wantY[i]} против {gotY[i]}");
            Assert.True(Math.Abs(wantDy[i] - gotDy[i]) <= 1e-6, $"GELU' {approximate} x={xs[i]}: {wantDy[i]} против {gotDy[i]}");
        }
    }
}
