#nullable enable
using System;
using AI.Geometry.Primitives;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Distances;

/// <summary>
/// Ближайшая точка отрезка и расстояние до него — единственная реализация (GJK, капсулы, ломаные берут её).
/// </summary>
public static class PointSegment
{
    /// <summary>
    /// Параметр t ∈ [0, 1] ближайшей к точке точки отрезка a + t·(b − a); у вырожденного отрезка (a = b) — 0.
    /// </summary>
    /// <param name="point">Точка.</param>
    /// <param name="a">Начало отрезка.</param>
    /// <param name="b">Конец отрезка.</param>
    public static double Parameter(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        double length = ab.LengthSquared;
        return length > 0 ? Math.Clamp((point - a).Dot(ab) / length, 0, 1) : 0;
    }

    /// <summary>
    /// Ближайшая к точке точка отрезка ab; у вырожденного отрезка — его точка.
    /// </summary>
    /// <param name="point">Точка.</param>
    /// <param name="a">Начало отрезка.</param>
    /// <param name="b">Конец отрезка.</param>
    public static Vector3 ClosestPoint(Vector3 point, Vector3 a, Vector3 b) => Vector3.Lerp(a, b, Parameter(point, a, b));

    /// <summary>
    /// Расстояние от точки до отрезка ab.
    /// </summary>
    /// <param name="point">Точка.</param>
    /// <param name="a">Начало отрезка.</param>
    /// <param name="b">Конец отрезка.</param>
    public static double Distance(Vector3 point, Vector3 a, Vector3 b) => point.DistanceTo(ClosestPoint(point, a, b));

    /// <summary>
    /// Расстояние от точки до отрезка (2D или 3D).
    /// </summary>
    /// <param name="point">Точка.</param>
    /// <param name="seg">Отрезок.</param>
    public static double Distance(Vector point, Segment seg)
    {
        ArgumentNullException.ThrowIfNull(seg);
        return Distance(Vector3.FromPoint(point, nameof(point)), Vector3.FromPoint(seg.A, nameof(seg)), Vector3.FromPoint(seg.B, nameof(seg)));
    }

    /// <summary>
    /// Ближайшая точка на отрезке к заданной точке (2D или 3D); у вырожденного отрезка — его точка.
    /// </summary>
    /// <param name="point">Точка.</param>
    /// <param name="seg">Отрезок.</param>
    public static Vector ClosestPoint(Vector point, Segment seg)
    {
        ArgumentNullException.ThrowIfNull(seg);
        return ClosestPoint(Vector3.FromPoint(point, nameof(point)), Vector3.FromPoint(seg.A, nameof(seg)), Vector3.FromPoint(seg.B, nameof(seg)))
            .ToVector(point.Count);
    }
}
