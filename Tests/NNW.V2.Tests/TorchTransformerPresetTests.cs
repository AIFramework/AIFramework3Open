using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using AI.ML.NeuralNetworks.V2;
using AI.ML.NeuralNetworks.V2.Nn;
using Xunit;

namespace NNW.V2.Tests;

/// <summary>
/// Пресет PyTorch для слоёв трансформера (волна 7, решение В1): <c>LikePyTorch</c> с весами из torch даёт тот же
/// выход, что <c>torch.nn.TransformerEncoderLayer</c> / <c>TransformerDecoderLayer</c> в eval, вход (T, B, E) как
/// <c>batch_first=False</c>. Умолчания V2 (Pre-LN, GELU, вход (B, T, E)) не меняются. Эталон — Tools/MathGolden/export_torch_transformer_golden.py; V2 считает во float32.
/// </summary>
public class TorchTransformerPresetTests
{
    private static readonly JsonElement Golden = JsonDocument.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "torch_transformer.json"))).RootElement;

    private static int Int(string name) => Golden.GetProperty(name).GetInt32();

    private static float[] Floats(JsonElement e) => [.. e.EnumerateArray().Select(x => (float)x.GetDouble())];

    private static int[] Ints(JsonElement e) => [.. e.EnumerateArray().Select(x => x.GetInt32())];

    private static Tensor Make(JsonElement data, JsonElement shape) => Tensor.From(Floats(data), new Shape(Ints(shape)));

    private static Dictionary<string, Tensor> State(JsonElement section) =>
        section.GetProperty("state").EnumerateObject()
            .ToDictionary(p => p.Name, p => Make(p.Value.GetProperty("data"), p.Value.GetProperty("shape")));

    private static void AssertClose(JsonElement expected, Tensor actual)
    {
        float[] want = Floats(expected);
        float[] got = actual.AsReadOnlySpan<float>().ToArray();

        Assert.Equal(want.Length, got.Length);

        for (int i = 0; i < want.Length; i++)
            Assert.True(Math.Abs(want[i] - got[i]) <= 1e-5f, $"[{i}]: PyTorch {want[i]}, V2 {got[i]}");
    }

    [Fact]
    public void EncoderLayer_LikePyTorch_MatchesTorch()
    {
        JsonElement section = Golden.GetProperty("encoder");
        var layer = TransformerEncoderLayer.LikePyTorch(Int("d_model"), Int("heads"), Int("ff"), dropout: 0f);

        layer.LoadStateDict(State(section));
        layer.Eval();

        AssertClose(section.GetProperty("y"), layer.Forward(Make(section.GetProperty("x"), section.GetProperty("shape"))));
    }

    [Fact]
    public void DecoderLayer_LikePyTorch_MatchesTorch()
    {
        JsonElement section = Golden.GetProperty("decoder");
        var layer = TransformerDecoderLayer.LikePyTorch(Int("d_model"), Int("heads"), Int("ff"), dropout: 0f);

        layer.LoadStateDict(State(section));
        layer.Eval();

        Tensor tgt = Make(section.GetProperty("tgt"), section.GetProperty("tgt_shape"));
        Tensor memory = Make(section.GetProperty("memory"), section.GetProperty("memory_shape"));

        AssertClose(section.GetProperty("z"), layer.Forward(tgt, memory));
    }

    /// <summary>batchFirst: true на транспонированном входе даёт транспонированный выход того же слоя.</summary>
    [Fact]
    public void EncoderLayer_BatchFirstLayout_IsTheSameLayer()
    {
        JsonElement section = Golden.GetProperty("encoder");
        var layer = TransformerEncoderLayer.LikePyTorch(Int("d_model"), Int("heads"), Int("ff"), dropout: 0f, batchFirst: true);

        layer.LoadStateDict(State(section));
        layer.Eval();

        Tensor x = Make(section.GetProperty("x"), section.GetProperty("shape")).Transpose(0, 1).Contiguous();

        AssertClose(section.GetProperty("y"), layer.Forward(x).Transpose(0, 1).Contiguous());
    }

    /// <summary>
    /// Имена параметров — полный путь, как named_parameters PyTorch. Раньше вложенность глубже одного уровня терялась,
    /// и self_attn.q_proj / cross_attn.q_proj затирали друг друга в StateDict.
    /// </summary>
    [Fact]
    public void StateDict_NestedNames_AreFullPaths()
    {
        var layer = new TransformerDecoderLayer(8, 2, 16);
        string[] names = [.. layer.NamedParameters().Select(n => n.name)];

        Assert.Contains("self_attn.q_proj.weight", names);
        Assert.Contains("cross_attn.q_proj.weight", names);
        Assert.Contains("ffn.up.bias", names);
        Assert.Equal(names.Length, names.Distinct().Count());
        Assert.Equal(names.Length, layer.StateDict().Count);
    }

    /// <summary>Умолчания V2 не тронуты: Pre-LN и GELU.</summary>
    [Fact]
    public void Defaults_StayPreLnGelu()
    {
        var layer = new TransformerEncoderLayer(8, 2, 16);

        Assert.True(layer.NormFirst);
        Assert.True(layer.BatchFirst);
        Assert.Equal("gelu", layer.ActivationName);
        Assert.False(TransformerEncoderLayer.LikePyTorch(8, 2).BatchFirst);
        Assert.False(TransformerEncoderLayer.LikePyTorch(8, 2).NormFirst);
        Assert.Equal("relu", TransformerDecoderLayer.LikePyTorch(8, 2).ActivationName);
    }
}
