#nullable enable
using System;
using AI.Geometry.Primitives;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Distances;

/// <summary>
/// Ближайшая точка треугольника — единственная реализация (тела GJK, тетраэдр, пары треугольников и 2D берут её).
/// </summary>
/// <remarks>
/// Зоны Вороного вершин, рёбер и грани (Эриксон, «Real-Time Collision Detection», 5.1.5). Вырожденный треугольник
/// (вершины на одной прямой или совпадают) сводится к ближайшей из трёх сторон, поэтому NaN не возникает.
/// </remarks>
public static class PointTriangle
{
    /// <summary>
    /// Барицентрические веса (U, V, W) ближайшей к p точки треугольника abc: точка = U·a + V·b + W·c, сумма весов 1.
    /// </summary>
    /// <param name="p">Точка.</param>
    /// <param name="a">Первая вершина.</param>
    /// <param name="b">Вторая вершина.</param>
    /// <param name="c">Третья вершина.</param>
    public static (double U, double V, double W) Weights(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        double d1 = ab.Dot(ap), d2 = ac.Dot(ap);
        if (d1 <= 0 && d2 <= 0)
            return (1, 0, 0);

        Vector3 bp = p - b;
        double d3 = ab.Dot(bp), d4 = ac.Dot(bp);
        if (d3 >= 0 && d4 <= d3)
            return (0, 1, 0);

        double vc = (d1 * d4) - (d3 * d2);
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
        {
            double t = Ratio(d1, d1 - d3);
            return (1 - t, t, 0);
        }

        Vector3 cp = p - c;
        double d5 = ab.Dot(cp), d6 = ac.Dot(cp);
        if (d6 >= 0 && d5 <= d6)
            return (0, 0, 1);

        double vb = (d5 * d2) - (d1 * d6);
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
        {
            double t = Ratio(d2, d2 - d6);
            return (1 - t, 0, t);
        }

        double va = (d3 * d6) - (d5 * d4);
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
        {
            double t = Ratio(d4 - d3, (d4 - d3) + (d5 - d6));
            return (0, 1 - t, t);
        }

        double denominator = va + vb + vc;
        if (denominator <= 0)
            return Degenerate(p, a, b, c);

        double v = vb / denominator, w = vc / denominator;
        return (1 - v - w, v, w);
    }

    /// <summary>
    /// Ближайшая точка треугольника abc к заданной точке (без выделения памяти).
    /// </summary>
    /// <param name="p">Точка.</param>
    /// <param name="a">Первая вершина.</param>
    /// <param name="b">Вторая вершина.</param>
    /// <param name="c">Третья вершина.</param>
    public static Vector3 ClosestPoint(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var (_, v, w) = Weights(p, a, b, c);
        return a + ((b - a) * v) + ((c - a) * w);
    }

    /// <summary>
    /// Ближайшая точка на треугольнике к заданной точке (2D или 3D).
    /// </summary>
    /// <param name="p">Точка.</param>
    /// <param name="tri">Треугольник.</param>
    public static Vector ClosestPoint(Vector p, Triangle tri)
    {
        ArgumentNullException.ThrowIfNull(tri);
        return ClosestPoint(Vector3.FromPoint(p, nameof(p)), Vector3.FromPoint(tri.A, nameof(tri)),
            Vector3.FromPoint(tri.B, nameof(tri)), Vector3.FromPoint(tri.C, nameof(tri))).ToVector(p.Count);
    }

    /// <summary>
    /// Расстояние от точки до треугольника (2D или 3D).
    /// </summary>
    /// <param name="p">Точка.</param>
    /// <param name="tri">Треугольник.</param>
    public static double Distance(Vector p, Triangle tri)
    {
        ArgumentNullException.ThrowIfNull(tri);
        Vector3 point = Vector3.FromPoint(p, nameof(p));
        return point.DistanceTo(ClosestPoint(point, Vector3.FromPoint(tri.A, nameof(tri)),
            Vector3.FromPoint(tri.B, nameof(tri)), Vector3.FromPoint(tri.C, nameof(tri))));
    }

    /// <summary>Вырожденный треугольник: ближайшая из трёх сторон</summary>
    private static (double, double, double) Degenerate(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        (double, double, double) best = (1, 0, 0);
        double bestDistance = double.PositiveInfinity;
        foreach (var (from, to, i, j) in new[] { (a, b, 0, 1), (b, c, 1, 2), (a, c, 0, 2) })
        {
            double t = PointSegment.Parameter(p, from, to);
            double distance = (Vector3.Lerp(from, to, t) - p).LengthSquared;
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = (i, j) switch
            {
                (0, 1) => (1 - t, t, 0),
                (1, 2) => (0, 1 - t, t),
                _ => (1 - t, 0, t),
            };
        }

        return best;
    }

    private static double Ratio(double numerator, double denominator) => denominator != 0 ? numerator / denominator : 0;
}
