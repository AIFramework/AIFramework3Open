using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;

namespace AI.MathUtils.Algebra;

/// <summary>
/// Метод Гаусса с выч. сложностью O(n^3)
/// </summary>
/// <remarks>
/// Прежнее имя. Исключение Гаусса реализовано один раз — <see cref="LuDecomposition"/> в ядре.
/// Переходник, в отличие от прежней реализации, не портит входные <c>A</c> и <c>B</c>.
/// </remarks>
[Serializable]
[Obsolete("Используйте AI.HighLevelFunctions.LuDecomposition.Solve — единственную реализацию решения СЛАУ общего вида.")]
public static class Gauss
{
    /// <summary>
    /// Решение СЛАУ методом Гаусса
    /// </summary>
    /// <param name="A">Матрица коэффициентов</param>
    /// <param name="B">Вектор свободных членов</param>
    /// <exception cref="InvalidOperationException">Матрица вырождена (в сообщении — номер столбца)</exception>
    public static Vector SolvingEquations(Matrix A, Vector B) => LuDecomposition.Solve(A, B);
}
