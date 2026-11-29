using AI.DataStructs.Algebraic;
using AI.Geometry.Fitting;
using AI.Geometry.Transforms;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>Срочные ошибки геометрии (разведка domain-duplicates §5.1: Г1, Г3).</summary>
public sealed class GeometryUrgentFixesTests
{
    /// <summary>Г1: окружность r = 5 со сдвигом 1e6 (координаты UTM) — r = 5 (было 40,29).</summary>
    [Fact]
    public void CircleFit_OnLargeOffset_RecoversRadius()
    {
        var points = new Vector[12];
        for (int i = 0; i < points.Length; i++)
        {
            double angle = 2 * Math.PI * i / points.Length;
            points[i] = new Vector([1e6 + 3 + (5 * Math.Cos(angle)), 1e6 - 2 + (5 * Math.Sin(angle))]);
        }

        var circle = CircleFit.AlgebraicFit(points);

        Assert.Equal(5, circle.Radius, 1e-6);
        Assert.Equal(1e6 + 3, circle.Center[0], 1e-6);
        Assert.Equal(1e6 - 2, circle.Center[1], 1e-6);
    }

    [Fact]
    public void CircleFit_CollinearPoints_IsAnError() =>
        Assert.Throws<ArgumentException>(() => CircleFit.AlgebraicFit([new Vector([0.0, 0]), new Vector([1.0, 1]), new Vector([2.0, 2])]));

    /// <summary>Г3: DLT по всем парам — восстановление точное, и пары после четвёртой влияют на результат.</summary>
    [Fact]
    public void Homography_UsesEveryPair()
    {
        var truth = new Homography(new Matrix(new double[,] { { 1.2, 0.1, 5 }, { -0.2, 0.9, -3 }, { 0.001, 0.002, 1 } }));
        Vector[] src = [.. Enumerable.Range(0, 8).Select(i => new Vector([10.0 * (i % 4), 7.0 * (i / 4) + (i * 1.3)]))];
        Vector[] dst = [.. src.Select(truth.Apply)];

        Homography exact = Homography.EstimateDLT(src, dst);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) Assert.Equal(truth.M[i, j], exact.M[i, j], 1e-8);

        // Сдвиг восьмой пары меняет оценку: прежде она была побитово равна оценке по первым четырём
        Vector[] moved = [.. dst];
        moved[7] = new Vector([moved[7][0] + 1, moved[7][1]]);
        Homography perturbed = Homography.EstimateDLT(src, moved);

        Assert.NotEqual(exact.M[0, 2], perturbed.M[0, 2]);
    }
}
