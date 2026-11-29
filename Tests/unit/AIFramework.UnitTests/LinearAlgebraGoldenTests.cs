using System.Text.Json;
using AI.ClassicMath.MatrixUtils;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using AI.ML.DataHandling.FeaturesTransforms;
using AI.Solvers.Chem.Dynamics;
using AI.Solvers.Chem.Structures;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Плотная линейная алгебра против эталонов: LU — scipy.linalg.lu и numpy.linalg (det, inv, solve),
/// SVD — numpy.linalg.svd, Кабш — алгоритм на numpy, PCA — sklearn.decomposition.PCA.
/// </summary>
/// <remarks>
/// Данные — <c>Golden/linalg.json</c>, выгрузка <c>Tools/MathGolden/export_linalg_golden.py</c>. В наборах есть
/// обычные матрицы, плохо обусловленные (Гильберт 8, обусловленность 1.5·10¹⁰), матрицы со сдвигом 10⁸ и вырожденные.
/// </remarks>
public class LinearAlgebraGoldenTests
{
    private const double Epsilon = 2.220446049250313e-16;

    private static readonly Lazy<JsonElement> s_data = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Golden", "linalg.json");

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));

        return document.RootElement.Clone();
    });

    private static IEnumerable<JsonElement> Cases(string section) => s_data.Value.GetProperty(section).EnumerateArray();

    // --- LU ---

    [Fact]
    public void Lu_FactorsAndPermutation_MatchScipyLu()
    {
        foreach (JsonElement item in Cases("lu"))
        {
            string name = item.GetProperty("name").GetString()!;
            Matrix a = ReadMatrix(item.GetProperty("a"));
            LuFactors factors = LuDecomposition.Decompose(a);

            Assert.Equal(ReadInts(item.GetProperty("perm")), factors.Permutation);

            // Та же схема выбора, что у getrf: множители совпадают до погрешности исключения. У плохо обусловленной
            // матрицы она растёт вместе с обусловленностью (Гильберт 8: 2·10⁻¹² в L — порядок блочного getrf)
            double scale = MaxAbs(a);
            double tolerance = item.TryGetProperty("cond", out JsonElement cond) ? Math.Max(1e-12, 0.01 * cond.GetDouble() * Epsilon) : 1e-12;
            AssertMatrixClose(ReadMatrix(item.GetProperty("l")), factors.Lower, tolerance, name + ": L");
            AssertMatrixClose(ReadMatrix(item.GetProperty("u")), factors.Upper, tolerance * scale, name + ": U");
        }
    }

    [Fact]
    public void Lu_Determinant_MatchesNumpy()
    {
        foreach (JsonElement item in Cases("lu"))
        {
            string name = item.GetProperty("name").GetString()!;
            Matrix a = ReadMatrix(item.GetProperty("a"));
            double expected = item.GetProperty("det").GetDouble();
            int n = a.Height;

            double canon = LuDecomposition.Determinant(a);

            // Погрешность определителя относительно произведения норм строк (неравенство Адамара)
            double hadamard = 1;
            for (int i = 0; i < n; i++)
            {
                double row = 0;
                for (int j = 0; j < n; j++) row += a[i, j] * a[i, j];
                hadamard *= Math.Sqrt(row);
            }

            Assert.True(Math.Abs(canon - expected) <= 64 * n * Epsilon * hadamard,
                $"{name}: det {canon:R}, numpy {expected:R}");

            // Все пути к определителю — один канон
            Assert.Equal(canon, a.Determinant);
#pragma warning disable CS0618
            Assert.Equal(canon, LU.Determinant(a));
#pragma warning restore CS0618
        }
    }

    [Fact]
    public void Lu_InverseAndSolve_MatchNumpy()
    {
        foreach (JsonElement item in Cases("lu").Where(c => !c.GetProperty("singular").GetBoolean()))
        {
            string name = item.GetProperty("name").GetString()!;
            Matrix a = ReadMatrix(item.GetProperty("a"));
            Vector b = ReadVector(item.GetProperty("b"));
            double condition = item.GetProperty("cond").GetDouble();

            // Обратная устойчивость: относительная ошибка решения порядка cond·ε
            double tolerance = 64 * Math.Max(condition, 1) * Epsilon;

            Matrix inverse = LuDecomposition.Inverse(a);
            Matrix expectedInverse = ReadMatrix(item.GetProperty("inv"));
            AssertMatrixClose(expectedInverse, inverse, tolerance * MaxAbs(expectedInverse), name + ": inv");
            AssertMatrixClose(inverse, a.GetInvertMatrix(), 0, name + ": GetInvertMatrix — тот же канон");

            Vector x = LuDecomposition.Solve(a, b);
            Vector expected = ReadVector(item.GetProperty("x"));
            double size = expected.Max(Math.Abs);

            for (int i = 0; i < x.Count; i++)
                Assert.True(Math.Abs(x[i] - expected[i]) <= tolerance * size, $"{name}: x[{i}] = {x[i]:R}, numpy {expected[i]:R}");
        }
    }

    [Fact]
    public void Lu_SingularMatrix_RefusesWithDependentColumn()
    {
        foreach (JsonElement item in Cases("lu").Where(c => c.GetProperty("singular").GetBoolean()))
        {
            string name = item.GetProperty("name").GetString()!;
            Matrix a = ReadMatrix(item.GetProperty("a"));
            int column = item.GetProperty("dependent_column").GetInt32();

            LuFactors factors = LuDecomposition.Decompose(a);

            Assert.True(factors.IsSingular, name);
            Assert.Equal(column, factors.SingularColumn);

            var solve = Assert.Throws<InvalidOperationException>(() => factors.Solve(new Vector(a.Height)));
            Assert.Contains($"столбец {column + 1} из {a.Height}", solve.Message);

            var inverse = Assert.Throws<InvalidOperationException>(() => a.GetInvertMatrix());
            Assert.Contains($"столбец {column + 1}", inverse.Message);
        }
    }

    [Fact]
    public void Lu_NotANumber_IsRefusedForSolveButPropagatesInDeterminant()
    {
        var a = new Matrix(new[,] { { 1.0, double.NaN }, { 2.0, 3.0 } });

        Assert.True(double.IsNaN(LuDecomposition.Determinant(a)));
        var error = Assert.Throws<InvalidOperationException>(() => LuDecomposition.Solve(a, new Vector(new[] { 1.0, 1.0 })));
        Assert.Contains("NaN", error.Message);
    }

    [Fact]
    public void Lu_SolveManyRightHandSides_EqualsColumnwiseSolve()
    {
        Matrix a = ReadMatrix(Cases("lu").First().GetProperty("a"));
        var rhs = new Matrix(a.Height, 3);
        for (int i = 0; i < a.Height; i++)
            for (int c = 0; c < 3; c++) rhs[i, c] = i - c + 0.5;

        LuFactors factors = LuDecomposition.Decompose(a);
        Matrix together = factors.Solve(rhs);

        for (int c = 0; c < 3; c++)
        {
            var column = new Vector(a.Height);
            for (int i = 0; i < a.Height; i++) column[i] = rhs[i, c];

            Vector single = factors.Solve(column);
            for (int i = 0; i < a.Height; i++) Assert.Equal(single[i], together[i, c]);
        }
    }

    // --- SVD ---

    [Fact]
    public void Svd_SingularValues_DescendAndMatchNumpy()
    {
        foreach (JsonElement item in Cases("svd"))
        {
            string name = item.GetProperty("name").GetString()!;
            Matrix a = ReadMatrix(item.GetProperty("a"));
            Vector expected = ReadVector(item.GetProperty("sigma"));

            (Matrix u, double[] sigma, Matrix v) = SingularValueDecomposition.Decompose(a);

            for (int i = 1; i < sigma.Length; i++)
                Assert.True(sigma[i - 1] >= sigma[i], $"{name}: σ не по убыванию: {sigma[i - 1]} < {sigma[i]}");

            for (int i = 0; i < expected.Count; i++)
                Assert.True(Math.Abs(sigma[i] - expected[i]) <= 1e-12 * expected[0], $"{name}: σ[{i}] = {sigma[i]:R}, numpy {expected[i]:R}");

            // A = U·Σ·Vᵀ после перестановки столбцов, U — ортонормированные столбцы (m ≥ n)
            var reconstructed = new Matrix(a.Height, a.Width);
            for (int i = 0; i < a.Height; i++)
                for (int j = 0; j < a.Width; j++)
                    for (int k = 0; k < sigma.Length; k++) reconstructed[i, j] += u[i, k] * sigma[k] * v[j, k];

            AssertMatrixClose(a, reconstructed, 1e-12 * expected[0], name + ": U·Σ·Vᵀ");

            if (a.Height >= a.Width)
                AssertMatrixClose(Matrix.Identity(a.Width), u.Transpose() * u, 1e-12, name + ": UᵀU");
        }
    }

    // --- Кабш ---

    [Fact]
    public void Kabsch_Rmsd_MatchesNumpy()
    {
        foreach (JsonElement item in Cases("kabsch"))
        {
            string name = item.GetProperty("name").GetString()!;
            MolecularStructure p = Structure(ReadMatrix(item.GetProperty("p")));
            MolecularStructure q = Structure(ReadMatrix(item.GetProperty("q")));
            double expected = item.GetProperty("rmsd").GetDouble();

            AlignmentResult result = StructureAlignment.Align(p, q);

            Assert.True(Math.Abs(result.Rmsd - expected) <= 1e-9 * Math.Max(1, expected), $"{name}: RMSD {result.Rmsd:R}, numpy {expected:R}");

            // Поворот, а не отражение и не вырожденная матрица: RᵀR = I, det R = +1
            AssertMatrixClose(Matrix.Identity(3), result.Rotation.Transpose() * result.Rotation, 1e-10, name + ": RᵀR");
            Assert.Equal(1, LuDecomposition.Determinant(result.Rotation), 10);
        }
    }

    // --- PCA ---

    [Fact]
    public void Pca_MatchesSklearn()
    {
        foreach (JsonElement item in Cases("pca"))
        {
            string name = item.GetProperty("name").GetString()!;
            Matrix x = ReadMatrix(item.GetProperty("x"));
            int k = item.GetProperty("k").GetInt32();

            var pca = new PCA(k);
            PCAInfo info = pca.Train(x);

            Vector variance = ReadVector(item.GetProperty("explained_variance"));
            Vector ratio = ReadVector(item.GetProperty("explained_variance_ratio"));
            Matrix components = ReadMatrix(item.GetProperty("components"));
            Matrix transform = ReadMatrix(item.GetProperty("transform"));
            Vector mean = ReadVector(item.GetProperty("mean"));

            for (int j = 0; j < mean.Count; j++)
                Assert.True(Math.Abs(pca.Mean[j] - mean[j]) <= 1e-12 * Math.Max(1, Math.Abs(mean[j])), $"{name}: среднее {j}");

            double top = variance[0];
            int compared = Math.Min(k, Math.Min(x.Height - 1, x.Width));

            for (int c = 0; c < compared; c++)
            {
                Assert.True(Math.Abs(pca.Eigenvalues[c] - variance[c]) <= 1e-10 * top, $"{name}: дисперсия {c}: {pca.Eigenvalues[c]:R}, sklearn {variance[c]:R}");
                Assert.True(Math.Abs((pca.Eigenvalues[c] / (info.SaveVar + info.LastVar)) - ratio[c]) <= 1e-10, $"{name}: доля {c}");

                // Знак компоненты как в sklearn: наибольший по модулю элемент положителен
                for (int f = 0; f < x.Width; f++)
                    Assert.True(Math.Abs(pca.Components[f, c] - components[c, f]) <= 1e-8, $"{name}: компонента {c}, признак {f}");
            }

            Matrix projected = pca.Transform(Rows(x, 5));
            double spread = Math.Sqrt(top);

            for (int i = 0; i < 5; i++)
                for (int c = 0; c < compared; c++)
                    Assert.True(Math.Abs(projected[i, c] - transform[i, c]) <= 1e-8 * Math.Max(1, spread), $"{name}: проекция [{i}, {c}]");
        }
    }

    // --- помощники ---

    private static MolecularStructure Structure(Matrix points)
    {
        var structure = new MolecularStructure();
        for (int i = 0; i < points.Height; i++) structure.Add("C", points[i, 0], points[i, 1], points[i, 2]);
        return structure;
    }

    private static Matrix Rows(Matrix x, int count)
    {
        var rows = new Matrix(count, x.Width);
        for (int i = 0; i < count; i++)
            for (int j = 0; j < x.Width; j++) rows[i, j] = x[i, j];
        return rows;
    }

    private static Matrix ReadMatrix(JsonElement element)
    {
        double[][] rows = [.. element.EnumerateArray().Select(row => row.EnumerateArray().Select(v => v.GetDouble()).ToArray())];
        var matrix = new Matrix(rows.Length, rows.Length == 0 ? 0 : rows[0].Length);
        for (int i = 0; i < rows.Length; i++)
            for (int j = 0; j < rows[i].Length; j++) matrix[i, j] = rows[i][j];
        return matrix;
    }

    private static Vector ReadVector(JsonElement element) => new([.. element.EnumerateArray().Select(v => v.GetDouble())]);

    private static int[] ReadInts(JsonElement element) => [.. element.EnumerateArray().Select(v => v.GetInt32())];

    private static double MaxAbs(Matrix m) => m.Data.Max(Math.Abs);

    private static void AssertMatrixClose(Matrix expected, Matrix actual, double tolerance, string label)
    {
        Assert.Equal(expected.Height, actual.Height);
        Assert.Equal(expected.Width, actual.Width);

        for (int i = 0; i < expected.Height; i++)
            for (int j = 0; j < expected.Width; j++)
                Assert.True(Math.Abs(expected[i, j] - actual[i, j]) <= tolerance,
                    $"{label}: [{i}, {j}] = {actual[i, j]:R}, ожидалось {expected[i, j]:R}");
    }
}
