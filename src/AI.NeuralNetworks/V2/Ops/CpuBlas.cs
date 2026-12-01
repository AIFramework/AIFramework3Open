using System;
using System.Runtime.CompilerServices;
using OpenBlasSharp;

namespace AI.ML.NeuralNetworks.V2.Ops;

/// <summary>
/// Необязательный ускоритель умножения матриц: <c>sgemm</c> OpenBLAS, регистрируется в <see cref="OpRegistry"/>.
/// </summary>
/// <remarks>
/// Регистрируется, только если проба прошла: есть и управляемая сборка OpenBlasSharp, и нативная libopenblas.
/// Иначе ядра в реестре нет, и операции считают управляемым кодом — с тем же результатом до округления float.
/// Обращения к типам OpenBlasSharp вынесены в отдельные методы без встраивания: сборку загружает JIT при первой
/// компиляции такого метода, и её отсутствие (<see cref="System.IO.FileNotFoundException"/>) ловится здесь же, а не
/// превращается в <see cref="TypeInitializationException"/> у вызывающего.
/// </remarks>
internal static class CpuBlas
{
    /// <summary>
    /// Ядро OpenBLAS для <see cref="OpRegistry"/> либо <c>null</c>, если библиотека недоступна.
    /// </summary>
    internal static SgemmKernel TryCreate() => Probe(TouchOpenBlas) ? Sgemm : null;

    /// <summary>
    /// Проба: вызывает <paramref name="touch"/> и сообщает, доступна ли библиотека. Отсутствие управляемой сборки
    /// (<see cref="System.IO.FileNotFoundException"/>, <see cref="System.IO.FileLoadException"/>,
    /// <see cref="BadImageFormatException"/>) и нативной (<see cref="DllNotFoundException"/>,
    /// <see cref="EntryPointNotFoundException"/>) — «недоступна».
    /// </summary>
    internal static bool Probe(Func<int> touch)
    {
        try
        {
            _ = touch();
            return true;
        }
        catch (Exception e) when (e is System.IO.FileNotFoundException or System.IO.FileLoadException or BadImageFormatException
                                      or DllNotFoundException or EntryPointNotFoundException or TypeLoadException)
        {
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int TouchOpenBlas() => OpenBlas.GetNumThreads();

    /// <summary>
    /// C = alpha * op(A) * op(B) + beta * C.
    /// op(A) is M×K, op(B) is K×N, C is M×N. All row-major.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static unsafe void Sgemm(
        ReadOnlySpan<float> a, ReadOnlySpan<float> b, Span<float> c,
        int M, int N, int K,
        bool transA, bool transB,
        float alpha, float beta)
    {
        if (M == 0 || N == 0 || K == 0) return;

        var tA = transA ? Transpose.Trans : Transpose.NoTrans;
        var tB = transB ? Transpose.Trans : Transpose.NoTrans;
        int lda = transA ? M : K;
        int ldb = transB ? K : N;
        int ldc = N;

        fixed (float* pA = a)
        fixed (float* pB = b)
        fixed (float* pC = c)
        {
            Blas.Sgemm(Order.RowMajor, tA, tB,
                M, N, K, alpha, pA, lda, pB, ldb, beta, pC, ldc);
        }
    }
}
