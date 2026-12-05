using System;
using System.IO;
using System.Linq;
using Complex = System.Numerics.Complex;
using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Реестр № 187 (волна 7): общая математика из AI.Microwave и AI.Solvers.Pde переехала в ядро. Эталон —
/// Golden/microwave_187.json из Tools/MathGolden/export_microwave_187_golden.py (scipy, numpy).
/// </summary>
public sealed class Microwave187GoldenTests
{
    private static readonly JsonElement Golden =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "microwave_187.json"))).RootElement;

    private static double[] Row(JsonElement e) => [.. e.EnumerateArray().Select(v => v.GetDouble())];

    private static double[,] Grid(JsonElement e)
    {
        double[][] rows = [.. e.EnumerateArray().Select(Row)];
        var grid = new double[rows.Length, rows[0].Length];
        for (int i = 0; i < rows.Length; i++)
            for (int j = 0; j < rows[0].Length; j++) grid[i, j] = rows[i][j];
        return grid;
    }

    /// <summary>
    /// Билинейная интерполяция — одна в ядре (было 3 копии: рельеф ×2, каверна) — совпадает с
    /// scipy RegularGridInterpolator(method="linear"), в том числе в углах и на правом краю.
    /// </summary>
    [Fact]
    public void Bilinear_MatchesScipy()
    {
        JsonElement b = Golden.GetProperty("bilinear");
        double[,] grid = Grid(b.GetProperty("grid"));
        double[] expected = Row(b.GetProperty("values"));
        double[][] points = [.. b.GetProperty("points").EnumerateArray().Select(Row)];

        for (int k = 0; k < points.Length; k++)
            Assert.Equal(expected[k], GridInterpolation.Bilinear(grid, points[k][0], points[k][1]), 12);
    }

    /// <summary>Веса узлов в сумме дают единицу; точка вне сетки — отказ, а не экстраполяция.</summary>
    [Fact]
    public void Bilinear_WeightsAndBounds()
    {
        BilinearWeights w = GridInterpolation.Weights(0.3, 0.8);
        Assert.Equal(1.0, w.W00 + w.W01 + w.W10 + w.W11, 15);
        Assert.Equal(new GridCell(3, 1.0), GridInterpolation.Cell(4.0, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => GridInterpolation.Cell(4.0001, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => GridInterpolation.Cell(double.NaN, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => GridInterpolation.Cell(0, 1));
    }

    /// <summary>
    /// ln det эрмитовой матрицы (было — свой комплексный Холецкий в Tr38901Channel без проверки положительной
    /// определённости) совпадает с numpy.linalg.slogdet; не положительно определённая — отказ.
    /// </summary>
    [Fact]
    public void LogDeterminantHermitian_MatchesNumpy()
    {
        foreach (JsonElement c in Golden.GetProperty("hermitian").EnumerateArray())
        {
            double[,] re = Grid(c.GetProperty("re")), im = Grid(c.GetProperty("im"));
            int n = re.GetLength(0);
            var a = new Complex[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++) a[i, j] = new Complex(re[i, j], im[i, j]);

            double expected = c.GetProperty("logdet").GetDouble();
            Assert.True(Math.Abs(CholeskyDecomposition.LogDeterminantHermitian(a) - expected) < 1e-10 * Math.Max(1, Math.Abs(expected)));
        }

        var indefinite = new Complex[,] { { 1, new Complex(0, 2) }, { new Complex(0, -2), 1 } };
        Assert.Throws<InvalidOperationException>(() => CholeskyDecomposition.LogDeterminantHermitian(indefinite));
    }

    /// <summary>
    /// Квантиль покрытия теперь — тип 1 канона Quantile.Of (было — взвешенный квантиль с единичными весами):
    /// то же значение на каждом уровне и то же, что numpy.quantile(method="inverted_cdf").
    /// </summary>
    [Fact]
    public void CoverageQuantile_IsInvertedCdf()
    {
        JsonElement q = Golden.GetProperty("quantile");
        double[] values = Row(q.GetProperty("values"));
        double[] levels = Row(q.GetProperty("levels"));
        double[] expected = Row(q.GetProperty("expected"));
        var ones = new Vector(values.Length);
        for (int i = 0; i < ones.Count; i++) ones[i] = 1;

        for (int k = 0; k < levels.Length; k++)
        {
            Assert.Equal(expected[k], Quantile.Of(values, levels[k], QuantileMethod.InvertedCdf));
            Assert.Equal(expected[k], WeightedStatistics.Quantile(new Vector(values), ones, levels[k]));
        }
    }
}
