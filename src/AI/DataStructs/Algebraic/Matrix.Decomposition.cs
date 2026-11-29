using AI.HighLevelFunctions;

namespace AI.DataStructs.Algebraic;

public partial class Matrix
{
    /// <summary>Определитель через канон LU (<see cref="LuDecomposition"/>)</summary>
    private double PivotedDeterminant() => LuDecomposition.Determinant(this);

    /// <summary>Обратная матрица через канон LU (<see cref="LuDecomposition"/>)</summary>
    /// <exception cref="System.InvalidOperationException">Матрица вырождена (в сообщении — номер столбца) или содержит не числа</exception>
    private Matrix PivotedInverse() => LuDecomposition.Inverse(this);
}
