using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;

namespace AI.MathUtils.Algebra;

/// <summary>
/// Метод Крамера
/// </summary>
/// <remarks>
/// Прежнее имя. Правило Крамера требует n + 1 определителей и теряет точность; систему решает канон
/// <see cref="LuDecomposition"/> — одно разложение. Абсолютный порог |det| &lt; 1e-12 заменён относительным.
/// </remarks>
[Serializable]
[Obsolete("Используйте AI.HighLevelFunctions.LuDecomposition.Solve — единственную реализацию решения СЛАУ общего вида.")]
public class Kramer
{
    /// <summary>
    /// Решение СЛАУ методом Крамера
    /// </summary>
    /// <param name="A">Матрица коэффициентов</param>
    /// <param name="B">Вектор свободных членов</param>
    /// <exception cref="InvalidOperationException">Матрица вырождена (в сообщении — номер столбца)</exception>
    public Vector SolvingEquations(Matrix A, Vector B)
    {
        if (!A.IsSquared)
            throw new InvalidOperationException("Матрица коэффициентов должна быть квадратной");

        if (A.Height != B.Count)
            throw new InvalidOperationException("Число строк матрицы A должно совпадать с длиной вектора B");

        return LuDecomposition.Solve(A, B);
    }
}
