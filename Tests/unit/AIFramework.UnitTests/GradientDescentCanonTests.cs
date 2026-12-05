using System;
using System.Collections.Generic;
using AI.DataStructs.Algebraic;
using AI.ML.DataHandling;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Старый <see cref="GradientDescent"/> (реестр № 75): частные производные — канон
/// <c>NumericalDifferentiation.Gradient</c> (центральные разности, реестр № 26), а не своя односторонняя разность.
/// </summary>
public sealed class GradientDescentCanonTests
{
    private static double Loss(Vector p, List<Vector> x, List<Vector> y)
    {
        double sum = 0;
        for (int i = 0; i < x.Count; i++)
        {
            double e = (p[0] * x[i][0]) + p[1] - y[i][0];
            sum += e * e;
        }

        return sum;
    }

    /// <summary>Градиент квадратичной функции совпадает с аналитическим 2·Σe·(x, 1) до ошибки центральной разности.</summary>
    [Fact]
    public void PartialDerivatives_MatchAnalyticGradient()
    {
        var data = new GradientDescentDataset();
        for (int i = 0; i < 5; i++) data.Add(i, (2.0 * i) + 1);

        var gd = new GradientDescent(new Vector(0.5, -0.3), Loss, data);
        Vector g = gd.PartialDerivatives(gd.Parammetrs, data.X, data.Y, Loss);

        double g0 = 0, g1 = 0;
        for (int i = 0; i < 5; i++)
        {
            double e = (0.5 * i) - 0.3 - ((2.0 * i) + 1);
            g0 += 2 * e * i;
            g1 += 2 * e;
        }

        // Односторонняя разность с шагом 1e-5 ошибалась бы на ~h·f''/2 ≈ 3e-4; центральная — на уровне округления
        Assert.Equal(g0, g[0], 6);
        Assert.Equal(g1, g[1], 6);
    }

    /// <summary>Спуск сходится к МНК-решению y = 2x + 1.</summary>
    [Fact]
    public void Decent_ConvergesToLeastSquares()
    {
        var data = new GradientDescentDataset();
        for (int i = 0; i < 5; i++) data.Add(i, (2.0 * i) + 1);

        var gd = new GradientDescent(new Vector(0.0, 0.0), Loss, data) { Norm = 0.01, Itterations = 5000 };
        gd.Decent();

        Assert.Equal(2.0, gd.Parammetrs[0], 6);
        Assert.Equal(1.0, gd.Parammetrs[1], 6);
    }
}
