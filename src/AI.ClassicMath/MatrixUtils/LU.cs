using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;

namespace AI.ClassicMath.MatrixUtils;

/// <summary>
/// LU-разложение с частичным выбором главного элемента: <c>P·A = L·U</c>.
/// </summary>
/// <remarks>
/// Прежнее имя. Разложение реализовано один раз — <see cref="LuDecomposition"/> в ядре; здесь только переходники.
/// </remarks>
[Serializable]
[Obsolete("Используйте AI.HighLevelFunctions.LuDecomposition — единственную реализацию LU-разложения.")]
public static class LU
{
    /// <summary>
    /// Нижнетреугольная L (единичная диагональ), верхнетреугольная U и перестановка строк:
    /// <c>perm[i]</c> — номер строки исходной матрицы на i-м месте.
    /// </summary>
    /// <param name="A">Квадратная матрица</param>
    public static (Matrix L, Matrix U, int[] perm) Decompose(Matrix A)
    {
        LuFactors factors = LuDecomposition.Decompose(A);
        return (factors.Lower, factors.Upper, factors.Permutation);
    }

    /// <summary>
    /// Решает систему <c>A·x = b</c>.
    /// </summary>
    public static Vector Solve(Matrix A, Vector b) => LuDecomposition.Solve(A, b);

    /// <summary>
    /// Определитель через LU-разложение; у вырожденной матрицы — 0, а не исключение.
    /// </summary>
    public static double Determinant(Matrix A) => LuDecomposition.Determinant(A);
}
