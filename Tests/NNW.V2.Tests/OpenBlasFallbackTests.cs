using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using AI.ML.NeuralNetworks.V2;
using AI.ML.NeuralNetworks.V2.Ops;
using Xunit;

namespace NNW.V2.Tests;

/// <summary>
/// OpenBLAS — необязательный ускоритель через <see cref="OpRegistry"/> (волна 6, решение Н8): без управляемой сборки
/// OpenBlasSharp и без нативной libopenblas операции считают управляемым кодом, а не падают.
/// </summary>
/// <remarks>
/// Прежде проба ловила только отсутствие нативной библиотеки: без OpenBlasSharp.dll первый же MatMul или Conv2d падал с
/// TypeInitializationException (в том же классе жили и im2col, которым BLAS не нужен).
/// </remarks>
public sealed class OpenBlasFallbackTests
{
    private const int Size = 48;

    /// <summary>Загружает AI.NeuralNetworks заново, пряча управляемую сборку или нативную библиотеку OpenBLAS.</summary>
    private sealed class HidingContext(string directory, bool hideManaged, bool hideNative) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly Load(AssemblyName name)
        {
            if (hideManaged && name.Name == "OpenBlasSharp")
                throw new FileNotFoundException("OpenBlasSharp спрятана тестом", name.Name + ".dll");

            string path = Path.Combine(directory, name.Name + ".dll");
            return name.Name!.StartsWith("AI", StringComparison.Ordinal) || name.Name == "OpenBlasSharp"
                ? File.Exists(path) ? LoadFromAssemblyPath(path) : null
                : null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) =>
            hideNative && unmanagedDllName.Contains("openblas", StringComparison.OrdinalIgnoreCase)
                ? throw new DllNotFoundException("libopenblas спрятана тестом")
                : IntPtr.Zero;
    }

    /// <summary>A·B размера <see cref="Size"/> из зерна, вычисленное в загруженной сборке; и есть ли в её реестре ускоритель.</summary>
    private static (float[] Product, bool Accelerated) Multiply(Assembly nn)
    {
        Type shapeType = nn.GetType("AI.ML.NeuralNetworks.V2.Shape", throwOnError: true)!;
        Type tensorType = nn.GetType("AI.ML.NeuralNetworks.V2.Tensor", throwOnError: true)!;
        Type dtype = nn.GetType("AI.ML.NeuralNetworks.V2.DType", throwOnError: true)!;
        Type registry = nn.GetType("AI.ML.NeuralNetworks.V2.Ops.OpRegistry", throwOnError: true)!;
        Type deviceType = nn.GetType("AI.ML.NeuralNetworks.V2.DeviceType", throwOnError: true)!;

        object shape = Activator.CreateInstance(shapeType, [new[] { Size, Size }])!;
        MethodInfo randn = tensorType.GetMethod("Randn")!;
        object float32 = Enum.Parse(dtype, "Float32");
        object a = randn.Invoke(null, [shape, new Random(1), float32, null])!;
        object b = randn.Invoke(null, [shape, new Random(2), float32, null])!;

        object y = nn.GetType("AI.ML.NeuralNetworks.V2.Ops.TensorOps", throwOnError: true)!
            .GetMethod("MatMul", [tensorType, tensorType])!.Invoke(null, [a, b])!;
        MethodInfo get = tensorType.GetMethod("GetFloat")!;

        var product = new float[Size * Size];
        for (int i = 0; i < Size; i++)
            for (int j = 0; j < Size; j++)
                product[(i * Size) + j] = (float)get.Invoke(y, [new[] { i, j }])!;

        object kernel = registry.GetMethod("TryGetSgemm")!.Invoke(null, [Enum.Parse(deviceType, "Cpu")]);

        return (product, kernel != null);
    }

    private static float[] Reference()
    {
        Tensor y = TensorOps.MatMul(Tensor.Randn(new Shape(Size, Size), new Random(1)), Tensor.Randn(new Shape(Size, Size), new Random(2)));
        var product = new float[Size * Size];
        for (int i = 0; i < Size; i++)
            for (int j = 0; j < Size; j++)
                product[(i * Size) + j] = y.GetFloat(i, j);
        return product;
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MissingOpenBlas_FallsBackToManagedCode(bool hideManaged, bool hideNative)
    {
        string directory = Path.GetDirectoryName(typeof(OpRegistry).Assembly.Location)!;
        var context = new HidingContext(directory, hideManaged, hideNative);

        try
        {
            Assembly nn = context.LoadFromAssemblyPath(typeof(OpRegistry).Assembly.Location);
            (float[] product, bool accelerated) = Multiply(nn);

            Assert.False(accelerated);

            float[] reference = Reference();
            for (int i = 0; i < product.Length; i++)
                Assert.True(Math.Abs(product[i] - reference[i]) <= 1e-4f * (1 + Math.Abs(reference[i])), $"элемент {i}: {product[i]} и {reference[i]}");
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>Проба отличает «библиотеки нет» от прочих ошибок: те не прячутся.</summary>
    [Fact]
    public void Probe_TreatsOnlyMissingLibraryAsUnavailable()
    {
        Assert.False(CpuBlas.Probe(() => throw new FileNotFoundException()));
        Assert.False(CpuBlas.Probe(() => throw new DllNotFoundException()));
        Assert.False(CpuBlas.Probe(() => throw new EntryPointNotFoundException()));
        Assert.True(CpuBlas.Probe(() => 4));
        Assert.Throws<InvalidOperationException>(() => CpuBlas.Probe(() => throw new InvalidOperationException()));
    }

    /// <summary>Ускоритель можно убрать из реестра: операции пойдут управляемым кодом с тем же результатом.</summary>
    [Fact]
    public void RemovingAccelerator_KeepsResult()
    {
        SgemmKernel registered = OpRegistry.TryGetSgemm(DeviceType.Cpu);
        float[] withAccelerator = Reference();

        try
        {
            OpRegistry.RegisterSgemm(DeviceType.Cpu, null);
            Assert.Null(OpRegistry.TryGetSgemm(DeviceType.Cpu));

            float[] managed = Reference();
            for (int i = 0; i < managed.Length; i++)
                Assert.True(Math.Abs(managed[i] - withAccelerator[i]) <= 1e-4f * (1 + Math.Abs(managed[i])));
        }
        finally
        {
            OpRegistry.RegisterSgemm(DeviceType.Cpu, registered);
        }
    }
}
