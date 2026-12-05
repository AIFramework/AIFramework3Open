using System;

namespace AI.HighLevelFunctions;

/// <summary>Ячейка регулярной сетки: левый узел и доля пути до правого.</summary>
/// <param name="Index">Левый узел ячейки, 0 … count − 2.</param>
/// <param name="Fraction">Доля от левого узла до правого, 0 … 1.</param>
public readonly record struct GridCell(int Index, double Fraction);

/// <summary>Веса четырёх узлов ячейки при билинейной интерполяции; в сумме единица.</summary>
/// <param name="W00">Узел (строка i, столбец j).</param>
/// <param name="W01">Узел (i, j + 1).</param>
/// <param name="W10">Узел (i + 1, j).</param>
/// <param name="W11">Узел (i + 1, j + 1).</param>
public readonly record struct BilinearWeights(double W00, double W01, double W10, double W11);

/// <summary>
/// Интерполяция на регулярной сетке — единственный дом билинейной интерполяции (реестр № 187, № 102): поиск ячейки,
/// веса узлов и значение. Совпадает с <c>scipy.interpolate.RegularGridInterpolator(method="linear")</c>.
/// </summary>
/// <remarks>
/// Веса отдаются отдельно для потребителей, которые пропускают узлы (пропуски в рельефе SRTM) и нормируют сумму
/// оставшихся весов сами.
/// </remarks>
public static class GridInterpolation
{
    /// <summary>
    /// Ячейка для дробной координаты узла: <paramref name="position"/> = 2,25 — узел 2 и четверть пути до узла 3.
    /// На правом краю (position = count − 1) — последняя ячейка с долей 1.
    /// </summary>
    /// <param name="position">Дробный номер узла, 0 … count − 1.</param>
    /// <param name="count">Число узлов по оси, не меньше 2.</param>
    /// <exception cref="ArgumentOutOfRangeException">Узлов меньше двух или координата вне [0; count − 1] или NaN.</exception>
    public static GridCell Cell(double position, int count)
    {
        if (count < 2)
            throw new ArgumentOutOfRangeException(nameof(count), count, "Для интерполяции нужно не меньше двух узлов.");
        if (!(position >= 0 && position <= count - 1))
            throw new ArgumentOutOfRangeException(nameof(position), position, $"Координата вне сетки [0; {count - 1}].");

        int index = Math.Min((int)position, count - 2);

        return new GridCell(index, position - index);
    }

    /// <summary>Веса четырёх узлов по долям вдоль столбцов <paramref name="s"/> и строк <paramref name="t"/>.</summary>
    /// <param name="s">Доля по столбцам (от j к j + 1).</param>
    /// <param name="t">Доля по строкам (от i к i + 1).</param>
    public static BilinearWeights Weights(double s, double t) =>
        new((1 - t) * (1 - s), (1 - t) * s, t * (1 - s), t * s);

    /// <summary>
    /// Билинейная интерполяция по сетке <c>grid[строка, столбец]</c> в дробной точке (строка <paramref name="row"/>,
    /// столбец <paramref name="column"/>).
    /// </summary>
    /// <param name="grid">Значения в узлах.</param>
    /// <param name="row">Дробный номер строки, 0 … rows − 1.</param>
    /// <param name="column">Дробный номер столбца, 0 … columns − 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">Точка вне сетки или по оси меньше двух узлов.</exception>
    public static double Bilinear(double[,] grid, double row, double column)
    {
        ArgumentNullException.ThrowIfNull(grid);

        return Bilinear(grid.GetLength(0), grid.GetLength(1), (i, j) => grid[i, j], row, column);
    }

    /// <summary>Билинейная интерполяция по сетке, заданной функцией узла <c>node(строка, столбец)</c>.</summary>
    /// <param name="rows">Число строк.</param>
    /// <param name="columns">Число столбцов.</param>
    /// <param name="node">Значение в узле.</param>
    /// <param name="row">Дробный номер строки.</param>
    /// <param name="column">Дробный номер столбца.</param>
    /// <exception cref="ArgumentOutOfRangeException">Точка вне сетки или по оси меньше двух узлов.</exception>
    public static double Bilinear(int rows, int columns, Func<int, int, double> node, double row, double column)
    {
        ArgumentNullException.ThrowIfNull(node);

        GridCell r = Cell(row, rows), c = Cell(column, columns);
        BilinearWeights w = Weights(c.Fraction, r.Fraction);
        int i = r.Index, j = c.Index;

        return (w.W00 * node(i, j)) + (w.W01 * node(i, j + 1)) + (w.W10 * node(i + 1, j)) + (w.W11 * node(i + 1, j + 1));
    }
}
