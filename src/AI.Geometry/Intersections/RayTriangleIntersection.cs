#nullable enable
using System;
using AI.Geometry.Numerics;
using AI.Geometry.Primitives;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение луча и треугольника (алгоритм Мёллера — Трумбора).
/// </summary>
/// <remarks>
/// Луч — это точки O + t·D при t ≥ 0. Параллельность проверяется относительно масштаба: определитель e₁·(D×e₂)
/// сравнивается с <see cref="Eps.Roundoff"/>·|e₁|·|e₂|·|D|, поэтому маленькие и далёкие треугольники не теряются.
/// </remarks>
public static class RayTriangleIntersection
{
    /// <summary>
    /// Параметр t ≥ 0 точки луча на треугольнике abc или null.
    /// </summary>
    /// <param name="origin">Начало луча.</param>
    /// <param name="direction">Направление луча.</param>
    /// <param name="a">Первая вершина.</param>
    /// <param name="b">Вторая вершина.</param>
    /// <param name="c">Третья вершина.</param>
    public static double? Intersect(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 edge1 = b - a, edge2 = c - a;
        Vector3 h = direction.Cross(edge2);
        double det = edge1.Dot(h);
        if (Eps.IsDegenerate(det, edge1.Length * edge2.Length * direction.Length))
            return null;

        double f = 1.0 / det;
        Vector3 s = origin - a;
        double u = f * s.Dot(h);
        if (u < 0 || u > 1)
            return null;

        Vector3 q = s.Cross(edge1);
        double v = f * direction.Dot(q);
        if (v < 0 || u + v > 1)
            return null;

        double t = f * edge2.Dot(q);
        return t >= 0 ? t : null;
    }

    /// <summary>
    /// Вычисляет параметр t пересечения луча с треугольником. Возвращает null, если пересечения нет или треугольник
    /// позади начала луча.
    /// </summary>
    /// <param name="ray">Луч (3D).</param>
    /// <param name="tri">Треугольник (3D).</param>
    public static double? Intersect(Ray ray, Triangle tri)
    {
        ArgumentNullException.ThrowIfNull(ray);
        ArgumentNullException.ThrowIfNull(tri);
        return Intersect(Vector3.FromVector(ray.Origin), Vector3.FromVector(ray.Direction),
            Vector3.FromVector(tri.A), Vector3.FromVector(tri.B), Vector3.FromVector(tri.C));
    }
}
