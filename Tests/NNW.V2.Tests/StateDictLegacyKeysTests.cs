using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using AI.ML.NeuralNetworks.V2;
using AI.ML.NeuralNetworks.V2.Nn;
using Xunit;

namespace NNW.V2.Tests;

/// <summary>
/// Состояние, сохраненное до полных имен (решение В1): ключ вложенного параметра терял все уровни, кроме имени
/// своего модуля. Старые ключи без столкновений переводятся с предупреждением; со столкновением — явная ошибка.
/// </summary>
public class StateDictLegacyKeysTests
{
    /// <summary>Блок внутри модели: <c>block.proj.weight</c>, старый ключ — <c>proj.weight</c>.</summary>
    private sealed class Inner : Module
    {
        private readonly Linear _proj;

        public Inner(int seed) => _proj = RegisterModule("proj", new Linear(2, 3, rng: new Random(seed)));

        public override Tensor Forward(Tensor input) => _proj.Forward(input);
    }

    private sealed class Outer : Module
    {
        private readonly Inner _block;

        public Outer(int seed) => _block = RegisterModule("block", new Inner(seed));

        public override Tensor Forward(Tensor input) => _block.Forward(input);
    }

    [Fact]
    public void OldKeys_NoCollision_TranslatedWithWarning()
    {
        var source = new Outer(seed: 1);
        Dictionary<string, Tensor> saved = source.StateDict();
        Assert.Contains("block.proj.weight", saved.Keys);
        var old = saved.ToDictionary(kv => kv.Key.Replace("block.", ""), kv => kv.Value);

        var target = new Outer(seed: 2);
        var listener = new WarningListener();
        Trace.Listeners.Add(listener);
        try
        {
            target.LoadStateDict(old);
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }

        Tensor x = Tensor.Randn(new Shape(4, 2), new Random(7));
        Assert.Equal(source.Forward(x).AsReadOnlySpan<float>().ToArray(), target.Forward(x).AsReadOnlySpan<float>().ToArray());
        Assert.Contains(listener.Messages, m => m.Contains("proj.weight → block.proj.weight"));
    }

    [Fact]
    public void OldKeys_Collision_ExplicitErrorNamingTheKeys()
    {
        var layer = new TransformerDecoderLayer(8, 2, 16);
        Dictionary<string, Tensor> state = layer.StateDict();

        // Старый файл: self_attn.q_proj.weight и cross_attn.q_proj.weight легли под один ключ q_proj.weight.
        var old = new Dictionary<string, Tensor> { ["q_proj.weight"] = state["cross_attn.q_proj.weight"] };

        var error = Assert.Throws<InvalidDataException>(() => layer.LoadStateDict(old, strict: false));

        Assert.Contains("потерей данных", error.Message);
        Assert.Contains("q_proj.weight → self_attn.q_proj.weight, cross_attn.q_proj.weight", error.Message);
        Assert.Contains("пересохраните", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NewKeys_LoadAsBefore_NoWarning()
    {
        var source = new Outer(seed: 3);
        var target = new Outer(seed: 4);

        IReadOnlyDictionary<string, string> keys = target.MapStateKeys(source.StateDict().Keys);

        Assert.All(keys, kv => Assert.Equal(kv.Key, kv.Value));
        target.LoadStateDict(source.StateDict());
    }

    private sealed class WarningListener : TraceListener
    {
        public List<string> Messages { get; } = [];

        public override void Write(string message) => Messages.Add(message);

        public override void WriteLine(string message) => Messages.Add(message);
    }
}
