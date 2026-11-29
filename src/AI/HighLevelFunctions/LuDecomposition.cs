using AI.DataStructs.Algebraic;
using System;

namespace AI.HighLevelFunctions;

/// <summary>
/// LU-разложение квадратной матрицы с частичным выбором главного элемента: <c>P·A = L·U</c>.
/// </summary>
/// <remarks>
/// <para>
/// Единственная реализация разложения общего вида во фреймворке. Определитель (<see cref="Matrix.Determinant"/>,
/// <c>mat.det</c>), обратная матрица (<see cref="Matrix.GetInvertMatrix"/>, <c>mat.inv</c>) и решение системы
/// (<c>mat.solve</c>) считаются только через него. Схема та же, что у LAPACK <c>getrf</c> и
/// <c>scipy.linalg.lu_factor</c>: на шаге k ведущим становится наибольший по модулю элемент столбца на диагонали и ниже.
/// </para>
/// <para>
/// Само разложение вырожденную матрицу не отвергает — как и <c>lu_factor</c>, оно доводится до конца, а
/// определитель такой матрицы равен произведению ведущих элементов (обычно 0). Отказ — дело решения и обращения:
/// они бросают исключение с номером столбца, который линейно зависит от предыдущих. Вырожденность определяется
/// относительным порогом: ведущий элемент не больше <c>n·ε·‖A‖∞</c>. Абсолютный порог зависит от масштаба:
/// 10⁻⁶·I размера 2×2 обусловлена идеально, хотя её определитель 10⁻¹².
/// </para>
/// <para>
/// Для симметричных положительно определённых матриц (матрицы Грама, гессианы, ковариации) правильный путь —
/// <see cref="CholeskyDecomposition"/>: он вдвое дешевле и честно сообщает, что матрица не положительно определена.
/// </para>
/// </remarks>
public static class LuDecomposition
{
    private const double MachineEpsilon = 2.220446049250313e-16;

    /// <summary>
    /// Раскладывает матрицу; вырожденная матрица разлагается без исключения.
    /// </summary>
    /// <param name="matrix">Квадратная матрица.</param>
    /// <exception cref="ArgumentNullException">Матрица не задана.</exception>
    /// <exception cref="ArgumentException">Матрица не квадратная.</exception>
    public static LuFactors Decompose(Matrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);

        if (matrix.Height != matrix.Width)
            throw new ArgumentException($"Матрица должна быть квадратной, а она {matrix.Height}×{matrix.Width}.", nameof(matrix));

        int n = matrix.Height;
        var lu = new double[n * n];
        Array.Copy(matrix.Data, lu, n * n);

        double norm = 0;

        for (int i = 0; i < n; i++)
        {
            double row = 0;
            ReadOnlySpan<double> values = lu.AsSpan(i * n, n);
            for (int j = 0; j < n; j++) row += Math.Abs(values[j]);
            norm = Math.Max(norm, row);
        }

        var permutation = new int[n];
        for (int i = 0; i < n; i++) permutation[i] = i;

        int sign = 1;

        for (int k = 0; k < n; k++)
        {
            int pivotRow = k;
            double largest = Math.Abs(lu[(k * n) + k]);

            for (int i = k + 1; i < n; i++)
            {
                double candidate = Math.Abs(lu[(i * n) + k]);
                if (candidate > largest)
                {
                    largest = candidate;
                    pivotRow = i;
                }
            }

            if (pivotRow != k)
            {
                Span<double> top = lu.AsSpan(k * n, n), bottom = lu.AsSpan(pivotRow * n, n);
                for (int j = 0; j < n; j++) (top[j], bottom[j]) = (bottom[j], top[j]);
                (permutation[k], permutation[pivotRow]) = (permutation[pivotRow], permutation[k]);
                sign = -sign;
            }

            double pivot = lu[(k * n) + k];

            // Столбец на диагонали и ниже нулевой: исключать нечего, U вырождена
            if (pivot == 0)
                continue;

            ReadOnlySpan<double> pivotTail = lu.AsSpan((k * n) + k + 1, n - k - 1);

            for (int i = k + 1; i < n; i++)
            {
                double factor = lu[(i * n) + k] / pivot;
                lu[(i * n) + k] = factor;

                if (factor == 0)
                    continue;

                Span<double> rowTail = lu.AsSpan((i * n) + k + 1, n - k - 1);
                for (int j = 0; j < rowTail.Length; j++) rowTail[j] -= factor * pivotTail[j];
            }
        }

        return new LuFactors(n, lu, permutation, sign, norm);
    }

    /// <summary>
    /// Определитель через разложение: знак перестановки на произведение ведущих элементов.
    /// </summary>
    /// <param name="matrix">Квадратная матрица.</param>
    /// <returns>Определитель; у вырожденной матрицы — произведение ведущих элементов, обычно 0.</returns>
    public static double Determinant(Matrix matrix) => Decompose(matrix).Determinant;

    /// <summary>
    /// Обратная матрица через разложение.
    /// </summary>
    /// <param name="matrix">Квадратная невырожденная матрица.</param>
    /// <exception cref="InvalidOperationException">Матрица вырождена (в сообщении — номер столбца) или содержит не числа.</exception>
    public static Matrix Inverse(Matrix matrix) => Decompose(matrix).Inverse();

    /// <summary>
    /// Решает систему <c>A·x = b</c>.
    /// </summary>
    /// <param name="matrix">Квадратная невырожденная матрица системы.</param>
    /// <param name="rightHandSide">Правая часть.</param>
    /// <exception cref="InvalidOperationException">Матрица вырождена (в сообщении — номер столбца) или содержит не числа.</exception>
    public static Vector Solve(Matrix matrix, Vector rightHandSide) => Decompose(matrix).Solve(rightHandSide);

    /// <summary>
    /// Решает систему <c>A·X = B</c> со многими правыми частями — столбцами <paramref name="rightHandSides"/>.
    /// </summary>
    /// <param name="matrix">Квадратная невырожденная матрица системы.</param>
    /// <param name="rightHandSides">Правые части по столбцам.</param>
    /// <exception cref="InvalidOperationException">Матрица вырождена (в сообщении — номер столбца) или содержит не числа.</exception>
    public static Matrix Solve(Matrix matrix, Matrix rightHandSides) => Decompose(matrix).Solve(rightHandSides);

    internal static double Tolerance(int order, double norm) => order * MachineEpsilon * norm;
}

/// <summary>
/// Результат LU-разложения <c>P·A = L·U</c>: множители, перестановка и решение систем по ним.
/// </summary>
/// <remarks>
/// Множители хранятся в одном массиве, как у LAPACK: под диагональю — L (единичная диагональ не хранится),
/// на диагонали и выше — U. Разложение считается один раз; решения для новых правых частей стоят O(n²).
/// </remarks>
public sealed class LuFactors
{
    private readonly double[] _lu;
    private readonly int[] _permutation;
    private readonly double _norm;

    internal LuFactors(int order, double[] lu, int[] permutation, int sign, double norm)
    {
        Order = order;
        _lu = lu;
        _permutation = permutation;
        Sign = sign;
        _norm = norm;
        SingularColumn = FindSingularColumn();
    }

    /// <summary>Порядок матрицы.</summary>
    public int Order { get; }

    /// <summary>Знак перестановки строк: +1 или −1.</summary>
    public int Sign { get; }

    /// <summary>
    /// Перестановка строк: <c>Permutation[i]</c> — номер строки исходной матрицы, стоящей на i-м месте.
    /// </summary>
    public int[] Permutation => (int[])_permutation.Clone();

    /// <summary>
    /// Номер первого (с нуля) столбца, ведущий элемент которого не больше порога <c>n·ε·‖A‖∞</c>, то есть столбца,
    /// линейно зависящего от предыдущих; −1, если матрица невырождена. Для матрицы с не числами — 0.
    /// </summary>
    public int SingularColumn { get; }

    /// <summary>Вырождена ли матрица численно (или содержит не числа).</summary>
    public bool IsSingular => SingularColumn >= 0;

    /// <summary>Определитель: знак перестановки на произведение ведущих элементов.</summary>
    public double Determinant
    {
        get
        {
            double determinant = Sign;
            for (int k = 0; k < Order; k++) determinant *= _lu[(k * Order) + k];
            return determinant;
        }
    }

    /// <summary>Нижнетреугольный множитель L с единичной диагональю.</summary>
    public Matrix Lower
    {
        get
        {
            int n = Order;
            var lower = new Matrix(n, n);

            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < i; j++) lower.Data[(i * n) + j] = _lu[(i * n) + j];
                lower.Data[(i * n) + i] = 1;
            }

            return lower;
        }
    }

    /// <summary>Верхнетреугольный множитель U.</summary>
    public Matrix Upper
    {
        get
        {
            int n = Order;
            var upper = new Matrix(n, n);

            for (int i = 0; i < n; i++)
                for (int j = i; j < n; j++) upper.Data[(i * n) + j] = _lu[(i * n) + j];

            return upper;
        }
    }

    /// <summary>
    /// Решает систему <c>A·x = b</c> по готовому разложению.
    /// </summary>
    /// <param name="rightHandSide">Правая часть длины <see cref="Order"/>.</param>
    /// <exception cref="ArgumentException">Длина правой части не равна порядку матрицы.</exception>
    /// <exception cref="InvalidOperationException">Матрица вырождена или содержит не числа.</exception>
    public Vector Solve(Vector rightHandSide)
    {
        ArgumentNullException.ThrowIfNull(rightHandSide);

        if (rightHandSide.Count != Order)
            throw new ArgumentException($"Длина правой части {rightHandSide.Count} не равна порядку матрицы {Order}.", nameof(rightHandSide));

        ThrowIfSingular();

        var x = new double[Order];
        for (int i = 0; i < Order; i++) x[i] = rightHandSide[_permutation[i]];

        Substitute(x);
        return new Vector(x);
    }

    /// <summary>
    /// Решает систему <c>A·X = B</c> со многими правыми частями — столбцами <paramref name="rightHandSides"/>.
    /// </summary>
    /// <param name="rightHandSides">Правые части по столбцам; число строк — <see cref="Order"/>.</param>
    /// <exception cref="ArgumentException">Число строк правой части не равно порядку матрицы.</exception>
    /// <exception cref="InvalidOperationException">Матрица вырождена или содержит не числа.</exception>
    public Matrix Solve(Matrix rightHandSides)
    {
        ArgumentNullException.ThrowIfNull(rightHandSides);

        if (rightHandSides.Height != Order)
            throw new ArgumentException($"Число строк правой части {rightHandSides.Height} не равно порядку матрицы {Order}.", nameof(rightHandSides));

        ThrowIfSingular();

        int n = Order, m = rightHandSides.Width;
        var result = new Matrix(n, m);
        var column = new double[n];

        for (int c = 0; c < m; c++)
        {
            for (int i = 0; i < n; i++) column[i] = rightHandSides.Data[(_permutation[i] * m) + c];

            Substitute(column);

            for (int i = 0; i < n; i++) result.Data[(i * m) + c] = column[i];
        }

        return result;
    }

    /// <summary>
    /// Обратная матрица по готовому разложению: n решений треугольных систем.
    /// </summary>
    /// <exception cref="InvalidOperationException">Матрица вырождена или содержит не числа.</exception>
    public Matrix Inverse()
    {
        ThrowIfSingular();

        int n = Order;
        var inverse = new Matrix(n, n);
        var column = new double[n];

        for (int c = 0; c < n; c++)
        {
            for (int i = 0; i < n; i++) column[i] = _permutation[i] == c ? 1 : 0;

            Substitute(column);

            for (int i = 0; i < n; i++) inverse.Data[(i * n) + c] = column[i];
        }

        return inverse;
    }

    // Прямой ход L·y = P·b (на входе уже переставленная правая часть) и обратный U·x = y — на месте
    private void Substitute(Span<double> x)
    {
        int n = Order;

        for (int i = 0; i < n; i++)
        {
            double sum = x[i];
            ReadOnlySpan<double> row = _lu.AsSpan(i * n, i);
            for (int j = 0; j < row.Length; j++) sum -= row[j] * x[j];
            x[i] = sum;
        }

        for (int i = n - 1; i >= 0; i--)
        {
            double sum = x[i];
            ReadOnlySpan<double> row = _lu.AsSpan((i * n) + i + 1, n - i - 1);
            for (int j = 0; j < row.Length; j++) sum -= row[j] * x[i + 1 + j];
            x[i] = sum / _lu[(i * n) + i];
        }
    }

    private int FindSingularColumn()
    {
        if (!double.IsFinite(_norm))
            return 0;

        double tolerance = LuDecomposition.Tolerance(Order, _norm);

        for (int k = 0; k < Order; k++)
        {
            if (Math.Abs(_lu[(k * Order) + k]) <= tolerance)
                return k;
        }

        return -1;
    }

    private void ThrowIfSingular()
    {
        if (!IsSingular)
            return;

        if (!double.IsFinite(_norm))
            throw new InvalidOperationException("Матрица содержит NaN или бесконечность — система не решается, обратной нет.");

        int k = SingularColumn;
        double pivot = Math.Abs(_lu[(k * Order) + k]);
        double tolerance = LuDecomposition.Tolerance(Order, _norm);

        throw new InvalidOperationException(
            $"Матрица вырождена: столбец {k + 1} из {Order} линейно зависит от предыдущих — ведущий элемент {pivot:G3} " +
            $"не больше порога n·ε·‖A‖∞ = {tolerance:G3}.");
    }
}
