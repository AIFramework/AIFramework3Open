#nullable enable
using System;
using AI.Geometry.Numerics;
using AI.Geometry.Primitives;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение трёх плоскостей — точка в 3D.
/// </summary>
public static class ThreePlanesIntersection
{
    /// <summary>
    /// Общая точка плоскостей nᵢ·X + dᵢ = 0 или null, если она не единственна (смешанное произведение нормалей не
    /// больше <see cref="Eps.Roundoff"/>·|n₁|·|n₂|·|n₃|).
    /// </summary>
    /// <param name="n1">Нормаль первой плоскости.</param>
    /// <param name="d1">Свободный член первой.</param>
    /// <param name="n2">Нормаль второй.</param>
    /// <param name="d2">Свободный член второй.</param>
    /// <param name="n3">Нормаль третьей.</param>
    /// <param name="d3">Свободный член третьей.</param>
    public static Vector3? Intersect(Vector3 n1, double d1, Vector3 n2, double d2, Vector3 n3, double d3)
    {
        Vector3 n1xn2 = n1.Cross(n2);
        double denominator = n1xn2.Dot(n3);
        if (Eps.IsDegenerate(denominator, n1.Length * n2.Length * n3.Length))
            return null;

        return ((n2.Cross(n3) * -d1) + (n3.Cross(n1) * -d2) + (n1xn2 * -d3)) / denominator;
    }

    /// <summary>
    /// Находит точку пересечения трёх плоскостей. Возвращает null, если решение не единственно.
    /// </summary>
    /// <param name="a">Первая плоскость.</param>
    /// <param name="b">Вторая плоскость.</param>
    /// <param name="c">Третья плоскость.</param>
    public static Vector? Intersect(Plane a, Plane b, Plane c)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(c);
        return Intersect(Vector3.FromVector(a.Normal), a.D, Vector3.FromVector(b.Normal), b.D, Vector3.FromVector(c.Normal), c.D)?.ToVector();
    }
}
