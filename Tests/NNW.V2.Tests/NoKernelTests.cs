using System;
using AI.ML.NeuralNetworks.V2;
using AI.ML.NeuralNetworks.V2.Nn;
using AI.ML.NeuralNetworks.V2.Ops;
using AI.ML.NeuralNetworks.V2.Storage;
using Xunit;

namespace NNW.V2.Tests;

/// <summary>
/// Операция без ядра на устройстве тензора — явный отказ <see cref="NoKernelException"/>, а не невнятное
/// «AsSpan не поддерживается» и не молчаливая подмена (точная GELU на CUDA, волна 7).
/// </summary>
public class NoKernelTests
{
    /// <summary>Хранилище «на GPU» без ядер: любое чтение памяти — ошибка, как у настоящего CudaStorage.</summary>
    private sealed class FakeDeviceStorage(long length) : TensorStorage(DType.Float32, Device.Cuda(), length)
    {
        public override Span<T> AsSpan<T>() => throw new InvalidOperationException("память устройства");

        public override ReadOnlySpan<T> AsReadOnlySpan<T>() => throw new InvalidOperationException("память устройства");

        protected override void DisposeCore(bool disposing) { }
    }

    private static Tensor OnDevice(int n) => new(new FakeDeviceStorage(n), new Shape(n), [1]);

    [Fact]
    public void ExactGelu_OnDeviceWithoutKernel_RefusesClearly()
    {
        var error = Assert.Throws<NoKernelException>(() => new GELU().Forward(OnDevice(4)));

        Assert.Equal("Gelu", error.Operation);
        Assert.Equal(DeviceType.Cuda, error.Device.Type);
        Assert.Contains("tanh", error.Message);
    }

    [Fact]
    public void BinaryOp_OnDeviceWithoutKernel_RefusesClearly() =>
        Assert.Throws<NoKernelException>(() => TensorOps.Add(OnDevice(3), OnDevice(3)));
}
