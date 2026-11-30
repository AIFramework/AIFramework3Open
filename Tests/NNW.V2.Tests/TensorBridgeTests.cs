using System;
using AI.DataStructs.Algebraic;
using AI.ML.NeuralNetworks.V2;
using Xunit;
using Tensor = AI.ML.NeuralNetworks.V2.Tensor;

namespace NNW.V2.Tests;

/// <summary>Мост Vector/Matrix ↔ V2.Tensor (Н2): неявные преобразования без потери точности, float32 — явно.</summary>
public class TensorBridgeTests
{
    [Fact]
    public void Vector_RoundTripsExactly_ThroughFloat64()
    {
        var v = new Vector(0.1, Math.PI, -1e-300, 1e300);
        Tensor t = v;
        Assert.Equal(DType.Float64, t.DType);
        Assert.Equal(new Shape(4), t.Shape);
        Vector back = t;
        Assert.Equal(v.ToArray(), back.ToArray());
    }

    [Fact]
    public void Matrix_RoundTripsExactly_RowMajor()
    {
        var m = new Matrix(2, 3);
        for (int i = 0; i < 2; i++)
            for (int j = 0; j < 3; j++)
                m[i, j] = (10 * i) + j + 0.1;

        Tensor t = m;
        Assert.Equal(new Shape(2, 3), t.Shape);
        Assert.Equal(12.1, t.AsReadOnlySpan<double>()[5]);
        Matrix back = t;
        for (int i = 0; i < 2; i++)
            for (int j = 0; j < 3; j++)
                Assert.Equal(m[i, j], back[i, j]);
    }

    [Fact]
    public void Float32_IsExplicit_AndWidensBackWithoutLoss()
    {
        var v = new Vector(0.1, 2.5);
        Tensor t = Tensor.FromVector(v, DType.Float32);
        Assert.Equal(DType.Float32, t.DType);
        Vector back = t;
        Assert.Equal((double)0.1f, back[0]);
        Assert.Equal(2.5, back[1]);
    }

    [Fact]
    public void WrongRank_IsAnError()
    {
        Tensor t = Tensor.FromMatrix(new Matrix(2, 2));
        Assert.Throws<ArgumentException>(() => { Vector _ = t; });
        Assert.Throws<ArgumentException>(() => { Matrix _ = Tensor.FromVector(new Vector(1.0, 2.0)); });
    }
}
