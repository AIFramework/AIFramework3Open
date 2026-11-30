using AI.Script.Binding;
using AI.Script.Hosting;
using AI.Script.Nn;
using AI.Script.Runtime;
using Xunit;
using V2Tensor = AI.ML.NeuralNetworks.V2.Tensor;

namespace AI.Script.UnitTests;

/// <summary>Тип <c>tensor</c> языка — тензор нейросетей V2 (Н3: NDTensor удалён).</summary>
public class TensorTypeTests
{
    [Fact]
    public void V2Tensor_IsTheScriptTensorType()
    {
        new ScriptHost().UseNeuralNetworks();

        Assert.Equal(ScriptType.Tensor, Marshaller.TypeOf(typeof(V2Tensor)));

        V2Tensor tensor = V2Tensor.From([1f, 2f, 3f]);
        ScriptValue value = Marshaller.FromClr(tensor);
        Assert.Equal(ScriptType.Tensor, value.Type);
        Assert.Same(tensor, Marshaller.ToClr(value, typeof(V2Tensor), "тест"));
        Assert.Equal("tensor", ScriptType.Tensor.ToName());
    }
}
