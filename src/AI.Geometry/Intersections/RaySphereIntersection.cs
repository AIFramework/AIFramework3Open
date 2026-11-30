#nullable enable
using System;
using AI.Geometry.Primitives;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение луча и шара.
/// </summary>
/// <remarks>
/// Луч — это точки O + t·D при t ≥ 0. Дискриминант считается через расстояние от центра до прямой луча, а корни —
/// устойчивой формой (без вычитания близких чисел), поэтому касательные лучи и далёкие шары не теряют точность.
/// </remarks>
public static class RaySphereIntersection
{
    /// <summary>
    /// Отрезок параметров [Enter, Exit] луча внутри шара или null; для начала внутри шара вход равен 0.
    /// </summary>
    /// <param name="origin">Начало луча.</param>
    /// <param name="direction">Направление луча (ненулевое).</param>
    /// <param name="center">Центр шара.</param>
    /// <param name="radius">Радиус.</param>
    public static (double Enter, double Exit)? Intersect(Vector3 origin, Vector3 direction, Vector3 center, double radius)
    {
        double a = direction.LengthSquared;
        if (a == 0)
            throw new ArgumentException("Направление луча нулевое", nameof(direction));

        Vector3 f = origin - center;
        double halfB = f.Dot(direction);
        Vector3 perpendicular = f - (direction * (halfB / a));
        double discriminant = (radius * radius) - perpendicular.LengthSquared;
        if (discriminant < 0)
            return null;

        double q = -halfB - (Math.CopySign(1.0, halfB) * Math.Sqrt(a * discriminant));
        double t1, t2;
        if (q == 0)
        {
            t1 = t2 = 0;
        }
        else
        {
            t1 = q / a;
            t2 = (f.LengthSquared - (radius * radius)) / q;
        }

        if (t1 > t2)
            (t1, t2) = (t2, t1);

        return t2 < 0 ? null : (Math.Max(t1, 0), t2);
    }

    /// <summary>
    /// Вычисляет параметры t пересечения луча со сферой. Возвращает null, если пересечения нет или шар позади луча.
    /// </summary>
    /// <param name="ray">Луч (3D).</param>
    /// <param name="sphere">Сфера.</param>
    /// <returns>(t1, t2) при t1 ≥ 0: часть луча внутри шара.</returns>
    public static (double t1, double t2)? Intersect(Ray ray, Sphere sphere)
    {
        ArgumentNullException.ThrowIfNull(ray);
        ArgumentNullException.ThrowIfNull(sphere);
        return Intersect(Vector3.FromVector(ray.Origin), Vector3.FromVector(ray.Direction), Vector3.FromVector(sphere.Center), sphere.Radius);
    }
}
