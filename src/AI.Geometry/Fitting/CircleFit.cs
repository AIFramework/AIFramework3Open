using System;
using AI.Geometry.Primitives;
using AI.Statistics;
using Matrix = AI.DataStructs.Algebraic.Matrix;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Fitting;

/// <summary>
/// Аппроксимация окружности по набору точек.
/// </summary>
public static class CircleFit
{
    /// <summary>
    /// Алгебраический метод Kåsa (линейная задача для x² + y² = ax + by + c).
    /// </summary>
    /// <remarks>
    /// Точки сначала центрируются, затем задача решается каноном МНК (<see cref="OrdinaryLeastSquares"/>, QR); три точки —
    /// точная подгонка. Прежде нормальные уравнения из сумм x², x·z собирались в исходных координатах: на окружности
    /// r = 5 со сдвигом 1e6 (координаты UTM) радиус выходил 40,29. Точки на одной прямой — <see cref="ArgumentException"/>.
    /// </remarks>
    public static Circle AlgebraicFit(Vector[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        int n = points.Length;
        if (n < 3) throw new ArgumentException("Для окружности нужно минимум три точки.", nameof(points));

        double mx = 0, my = 0;
        for (int i = 0; i < n; i++) { mx += points[i][0]; my += points[i][1]; }
        mx /= n; my /= n;

        var design = new Matrix(n, 3);
        var response = new Vector(n);
        for (int i = 0; i < n; i++)
        {
            double u = points[i][0] - mx, v = points[i][1] - my;
            design[i, 0] = u;
            design[i, 1] = v;
            design[i, 2] = 1;
            response[i] = (u * u) + (v * v);
        }

        LeastSquaresFit fit = OrdinaryLeastSquares.Fit(design, response);
        if (fit.Rank < 3)
            throw new ArgumentException("Точки лежат на одной прямой: окружность не определена.", nameof(points));

        double a = fit.Coefficients[0] / 2.0, b = fit.Coefficients[1] / 2.0;
        double r = Math.Sqrt(fit.Coefficients[2] + (a * a) + (b * b));

        return new Circle(new Vector(new[] { mx + a, my + b }), r);
    }

    /// <summary>
    /// RANSAC для аппроксимации окружности.
    /// </summary>
    public static (Circle circle, bool[] inliers) Ransac(
        Vector[] points, int iterations = 500, double threshold = 1.0, Random rng = null)
    {
        rng ??= new Random(42);
        int n = points.Length;
        Circle bestCircle = null;
        bool[] bestInliers = new bool[n];
        int bestCount = 0;

        for (int iter = 0; iter < iterations; iter++)
        {
            int i0 = rng.Next(n);
            int i1 = rng.Next(n);
            int i2 = rng.Next(n);
            while (i1 == i0) i1 = rng.Next(n);
            while (i2 == i0 || i2 == i1) i2 = rng.Next(n);

            var sample = new[] { points[i0], points[i1], points[i2] };
            Circle c;
            try { c = AlgebraicFit(sample); }
            catch { continue; }

            if (double.IsNaN(c.Radius) || double.IsInfinity(c.Radius)) continue;

            int count = 0;
            var inliers = new bool[n];
            for (int k = 0; k < n; k++)
            {
                var diff = points[k] - c.Center;
                double dist = Math.Abs(Math.Sqrt(Vector.Dot(diff, diff)) - c.Radius);
                if (dist <= threshold) { inliers[k] = true; count++; }
            }

            if (count > bestCount)
            {
                bestCount = count;
                bestCircle = c;
                bestInliers = inliers;
            }
        }

        return (bestCircle, bestInliers);
    }
}
