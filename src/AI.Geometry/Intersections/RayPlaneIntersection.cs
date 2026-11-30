#nullable enable
using System;
using AI.Geometry.Primitives;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение луча и плоскости: параметр <see cref="LinePlaneIntersection.Parameter(Vector3, Vector3, Vector3, double)"/>
/// при t ≥ 0.
/// </summary>
public static class RayPlaneIntersection
{
    /// <summary>
    /// Параметр t ≥ 0 пересечения луча с плоскостью n·X + d = 0 или null (параллелен или плоскость позади начала).
    /// </summary>
    /// <param name="origin">Начало луча.</param>
    /// <param name="direction">Направление луча.</param>
    /// <param name="normal">Нормаль плоскости.</param>
    /// <param name="offset">Свободный член d.</param>
    public static double? Intersect(Vector3 origin, Vector3 direction, Vector3 normal, double offset)
        => LinePlaneIntersection.Parameter(origin, direction, normal, offset) is double t && t >= 0 ? t : null;

    /// <summary>
    /// Вычисляет параметр t пересечения луча с плоскостью. Возвращает null, если луч параллелен плоскости или
    /// плоскость позади его начала.
    /// </summary>
    /// <param name="ray">Луч (3D).</param>
    /// <param name="plane">Плоскость.</param>
    public static double? Intersect(Ray ray, Plane plane)
    {
        ArgumentNullException.ThrowIfNull(ray);
        ArgumentNullException.ThrowIfNull(plane);
        return Intersect(Vector3.FromVector(ray.Origin), Vector3.FromVector(ray.Direction), Vector3.FromVector(plane.Normal), plane.D);
    }
}
