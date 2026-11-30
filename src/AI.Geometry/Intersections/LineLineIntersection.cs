#nullable enable
using System;
using AI.Geometry.Numerics;
using AI.Geometry.Primitives;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение двух прямых на плоскости.
/// </summary>
public static class LineLineIntersection
{
    /// <summary>
    /// Находит точку пересечения двух 2D-прямых. Возвращает null, если прямые параллельны: определитель
    /// a₁b₂ − a₂b₁ не больше <see cref="Eps.Roundoff"/>·|(a₁, b₁)|·|(a₂, b₂)|.
    /// </summary>
    /// <param name="a">Первая прямая.</param>
    /// <param name="b">Вторая прямая.</param>
    public static Vector? Intersect(Line2D a, Line2D b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var (a1, b1, c1) = a.ToGeneral();
        var (a2, b2, c2) = b.ToGeneral();
        double det = a1 * b2 - a2 * b1;
        if (Eps.IsDegenerate(det, Math.Sqrt((a1 * a1) + (b1 * b1)) * Math.Sqrt((a2 * a2) + (b2 * b2))))
            return null;

        double x = (b1 * c2 - b2 * c1) / det;
        double y = (a2 * c1 - a1 * c2) / det;
        return new Vector(x, y);
    }
}
