using System;
using AI.ML.NeuralNetworks.V2.Ops;

namespace AI.ML.NeuralNetworks.V2.Nn;

/// <summary>ReLU как Module (для использования в Sequential).</summary>
public sealed class ReLU : Module
{
    /// <inheritdoc/>
    public override Tensor Forward(Tensor input) => TensorOps.Relu(input);
}

/// <summary>Sigmoid как Module.</summary>
public sealed class Sigmoid : Module
{
    /// <inheritdoc/>
    public override Tensor Forward(Tensor input) => TensorOps.Sigmoid(input);
}

/// <summary>Tanh как Module.</summary>
public sealed class Tanh : Module
{
    /// <inheritdoc/>
    public override Tensor Forward(Tensor input) => TensorOps.Tanh(input);
}

/// <summary>GELU: точная формула через erf (по умолчанию, как torch.nn.GELU) или tanh-приближение.</summary>
public sealed class GELU : Module
{
    /// <summary>Создать.</summary>
    /// <param name="approximate"><c>"none"</c> — точная формула, <c>"tanh"</c> — приближение (как в PyTorch).</param>
    public GELU(string approximate = "none")
    {
        Approximate = approximate switch
        {
            "none" or "tanh" => approximate,
            _ => throw new ArgumentException($"approximate: \"none\" или \"tanh\", а не \"{approximate}\"", nameof(approximate)),
        };
    }

    /// <summary>Вариант формулы: <c>"none"</c> или <c>"tanh"</c>.</summary>
    public string Approximate { get; }

    /// <inheritdoc/>
    public override Tensor Forward(Tensor input) => Approximate == "tanh" ? TensorOps.GeluTanh(input) : TensorOps.Gelu(input);
}

/// <summary>SiLU/Swish: x * sigmoid(x).</summary>
public sealed class SiLU : Module
{
    /// <inheritdoc/>
    public override Tensor Forward(Tensor input) => TensorOps.Silu(input);
}
