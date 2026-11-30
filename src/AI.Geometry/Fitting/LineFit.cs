using System;
using AI.Geometry.Numerics;
using System.Linq;
using AI.Statistics;
using Matrix = AI.DataStructs.Algebraic.Matrix;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Fitting;

/// <summary>
/// Аппроксимация прямой по набору точек.
/// </summary>
public static class LineFit
{
    /// <summary>
    /// МНК (y = kx + b) — обычная регрессия.
    /// </summary>
    /// <remarks>
    /// Частный случай МНК ядра (<see cref="OrdinaryLeastSquares"/>) с матрицей плана [1, x]: он центрирует x и не
    /// строит нормальных уравнений, поэтому точен и при больших координатах (x порядка 10⁸). Все точки с одним x —
    /// вертикальная прямая, наклон не определён: МНК ядра отдаёт решение наименьшей нормы (наклон 0, свободный член —
    /// среднее y) с предупреждением; здесь его нести некуда, поэтому такая выборка — исключение, а не тихий ответ.
    /// </remarks>
    /// <exception cref="ArgumentException">Точек не больше двух (МНК ядра требует остаточных степеней свободы) либо все x одинаковы.</exception>
    public static (double slope, double intercept) Ols(Vector[] points)
    {
        int n = points.Length;
        var design = new Matrix(n, 2);
        var response = new Vector(n);

        for (int i = 0; i < n; i++)
        {
            design[i, 0] = 1;
            design[i, 1] = points[i][0];
            response[i] = points[i][1];
        }

        LeastSquaresFit fit = OrdinaryLeastSquares.Fit(design, response);

        if (fit.Rank < 2)
            throw new ArgumentException("Все точки лежат на одной вертикали (x одинаковы): наклон прямой y = kx + b не определён.", nameof(points));

        return (fit.Coefficients[1], fit.Coefficients[0]);
    }

    /// <summary>
    /// Полный МНК (Total Least Squares) — через собственное разложение ковариационной матрицы 2×2.
    /// </summary>
    public static (Vector direction, Vector point) Tls(Vector[] points)
    {
        double[] xs = [.. points.Select(p => p[0])];
        double[] ys = [.. points.Select(p => p[1])];
        double mx = xs.Average(), my = ys.Average();

        // Ковариационная матрица 2×2 (общий делитель на направление не влияет)
        double cxx = Statistic.CalcVariance(xs);
        double cxy = Statistic.Cov(xs, ys);
        double cyy = Statistic.CalcVariance(ys);

        // Собственный вектор для наибольшего собственного значения матрицы [[cxx,cxy],[cxy,cyy]]
        double trace = cxx + cyy;
        double det = cxx * cyy - cxy * cxy;
        double disc = Math.Sqrt(Math.Max(0, trace * trace / 4 - det));
        double lambda1 = trace / 2 + disc;

        double vx, vy;
        if (!Eps.IsDegenerate(cxy, Math.Max(cxx, cyy)))
        {
            vx = lambda1 - cyy;
            vy = cxy;
        }
        else
        {
            vx = cxx >= cyy ? 1 : 0;
            vy = cxx >= cyy ? 0 : 1;
        }

        double len = Math.Sqrt(vx * vx + vy * vy);
        var direction = new Vector(new[] { vx / len, vy / len });
        var center = new Vector(new[] { mx, my });
        return (direction, center);
    }

    /// <summary>
    /// RANSAC для аппроксимации прямой.
    /// </summary>
    public static (double slope, double intercept, bool[] inliers) Ransac(
        Vector[] points, int iterations = 500, double threshold = 1.0, Random rng = null)
    {
        rng ??= new Random(42);
        int n = points.Length;
        double bestSlope = 0, bestIntercept = 0;
        bool[] bestInliers = new bool[n];
        int bestCount = 0;

        for (int iter = 0; iter < iterations; iter++)
        {
            int i1 = rng.Next(n), i2 = rng.Next(n);
            while (i2 == i1) i2 = rng.Next(n);

            double x1 = points[i1][0], y1 = points[i1][1];
            double x2 = points[i2][0], y2 = points[i2][1];
            double dx = x2 - x1;

            if (Eps.IsDegenerate(dx, Math.Max(Math.Abs(x1), Math.Abs(x2)))) continue;

            double slope = (y2 - y1) / dx;
            double intercept = y1 - slope * x1;

            int count = 0;
            var inliers = new bool[n];
            double norm = Math.Sqrt(slope * slope + 1);

            for (int k = 0; k < n; k++)
            {
                double dist = Math.Abs(points[k][1] - slope * points[k][0] - intercept) / norm;
                if (dist <= threshold)
                {
                    inliers[k] = true;
                    count++;
                }
            }

            if (count > bestCount)
            {
                bestCount = count;
                bestSlope = slope;
                bestIntercept = intercept;
                bestInliers = inliers;
            }
        }

        return (bestSlope, bestIntercept, bestInliers);
    }
}
