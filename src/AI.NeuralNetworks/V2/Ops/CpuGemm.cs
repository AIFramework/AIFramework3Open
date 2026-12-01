using System;

namespace AI.ML.NeuralNetworks.V2.Ops;

/// <summary>
/// Выбор ускорителя умножения матриц на CPU: ядро из <see cref="OpRegistry"/>, если операция достаточно велика.
/// </summary>
internal static class CpuGemm
{
    /// <summary>Порог M·N·K: на меньших матрицах вызов библиотеки дороже управляемого цикла.</summary>
    internal const long Threshold = 512;

    /// <summary>
    /// Зарегистрированное ядро <c>sgemm</c> для CPU либо <c>null</c> — тогда вызывающий считает управляемым кодом.
    /// </summary>
    internal static SgemmKernel For(long m, long n, long k)
        => m * n * k > Threshold ? OpRegistry.TryGetSgemm(DeviceType.Cpu) : null;

    /// <summary>C = alpha · op(A) · op(B) + beta · C, row-major.</summary>
    internal static void Run(
        this SgemmKernel kernel,
        ReadOnlySpan<float> a, ReadOnlySpan<float> b, Span<float> c,
        int m, int n, int k,
        bool transA = false, bool transB = false,
        float alpha = 1f, float beta = 0f)
        => kernel(a, b, c, m, n, k, transA, transB, alpha, beta);
}
