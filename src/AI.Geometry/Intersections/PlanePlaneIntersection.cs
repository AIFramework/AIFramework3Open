#nullable enable
using System;
using AI.Geometry.Numerics;
using AI.Geometry.Primitives;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение двух плоскостей — прямая в 3D.
/// </summary>
public static class PlanePlaneIntersection
{
    /// <summary>
    /// Точка и направление прямой пересечения плоскостей n₁·X + d₁ = 0 и n₂·X + d₂ = 0 или null, если плоскости
    /// параллельны (|n₁×n₂| не больше <see cref="Eps.Roundoff"/>·|n₁|·|n₂|).
    /// </summary>
    /// <param name="normal1">Нормаль первой плоскости.</param>
    /// <param name="offset1">Свободный член первой.</param>
    /// <param name="normal2">Нормаль второй плоскости.</param>
    /// <param name="offset2">Свободный член второй.</param>
    /// <returns>Ближайшая к началу координат точка прямой и направление n₁×n₂.</returns>
    public static (Vector3 Point, Vector3 Direction)? Intersect(Vector3 normal1, double offset1, Vector3 normal2, double offset2)
    {
        Vector3 direction = normal1.Cross(normal2);
        double length2 = direction.LengthSquared;
        if (Eps.IsDegenerate(Math.Sqrt(length2), normal1.Length * normal2.Length))
            return null;

        // P = (−d₁·(n₂×u) − d₂·(u×n₁)) / |u|²
        Vector3 point = ((normal2.Cross(direction) * -offset1) + (direction.Cross(normal1) * -offset2)) / length2;
        return (point, direction);
    }

    /// <summary>
    /// Находит прямую пересечения двух плоскостей. Возвращает null, если плоскости параллельны.
    /// </summary>
    /// <param name="a">Первая плоскость.</param>
    /// <param name="b">Вторая плоскость.</param>
    public static Line3D? Intersect(Plane a, Plane b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return Intersect(Vector3.FromVector(a.Normal), a.D, Vector3.FromVector(b.Normal), b.D) is var (point, direction)
            ? new Line3D(point.ToVector(), direction.ToVector())
            : null;
    }
}
