using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;

namespace AI.ClassicMath.MatrixUtils;

/// <summary>
/// Сингулярное разложение: A = U·Σ·Vᵀ.
/// </summary>
/// <remarks>
/// Прежнее имя. Разложение реализовано один раз — <see cref="SingularValueDecomposition"/> в ядре.
/// </remarks>
[Serializable]
[Obsolete("Используйте AI.HighLevelFunctions.SingularValueDecomposition — единственную реализацию SVD.")]
public static class Svd
{
    /// <summary>SVD с сингулярными числами как Vector.</summary>
    public static (Matrix U, Vector Sigma, Matrix V) DecomposeVector(Matrix A, int maxSweeps = 200, double eps = 1e-12)
        => SingularValueDecomposition.DecomposeVector(A, maxSweeps, eps);

    /// <summary>SVD: U, сингулярные числа по убыванию, V.</summary>
    public static (Matrix U, double[] sigma, Matrix V) Decompose(Matrix A, int maxSweeps = 200, double eps = 1e-12)
        => SingularValueDecomposition.Decompose(A, maxSweeps, eps);
}
