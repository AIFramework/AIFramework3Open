#nullable enable
using System;
using AI.Geometry.Numerics;
using AI.Geometry.Primitives;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение прямой и плоскости в 3D — единственная формула параметра (луч, отрезок и трассировка Microwave берут её).
/// </summary>
public static class LinePlaneIntersection
{
    /// <summary>
    /// Параметр t точки P + t·D на плоскости n·X + d = 0 или null, если прямая параллельна плоскости
    /// (|n·D| не больше <see cref="Eps.Roundoff"/>·|n|·|D|).
    /// </summary>
    /// <param name="point">Точка прямой.</param>
    /// <param name="direction">Направление прямой.</param>
    /// <param name="normal">Нормаль плоскости (не обязательно единичная).</param>
    /// <param name="offset">Свободный член d уравнения n·X + d = 0.</param>
    public static double? Parameter(Vector3 point, Vector3 direction, Vector3 normal, double offset)
    {
        double denominator = normal.Dot(direction);
        if (Eps.IsDegenerate(denominator, normal.Length * direction.Length))
            return null;

        return -(normal.Dot(point) + offset) / denominator;
    }

    /// <summary>
    /// Параметр t точки P + t·D на плоскости через точку <paramref name="planePoint"/> с нормалью <paramref name="normal"/>.
    /// </summary>
    /// <param name="point">Точка прямой.</param>
    /// <param name="direction">Направление прямой.</param>
    /// <param name="planePoint">Точка плоскости.</param>
    /// <param name="normal">Нормаль плоскости.</param>
    public static double? Parameter(Vector3 point, Vector3 direction, Vector3 planePoint, Vector3 normal)
        => Parameter(point, direction, normal, -normal.Dot(planePoint));

    /// <summary>
    /// Находит точку пересечения прямой и плоскости. Возвращает null, если прямая параллельна плоскости.
    /// </summary>
    /// <param name="line">Прямая (3D).</param>
    /// <param name="plane">Плоскость.</param>
    public static Vector? Intersect(Line3D line, Plane plane)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(plane);
        Vector3 point = Vector3.FromVector(line.Point), direction = Vector3.FromVector(line.Direction);
        return Parameter(point, direction, Vector3.FromVector(plane.Normal), plane.D) is double t
            ? (point + (direction * t)).ToVector()
            : null;
    }
}
