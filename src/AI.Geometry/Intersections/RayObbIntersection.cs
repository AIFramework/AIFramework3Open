#nullable enable
using System;
using AI.Geometry.Primitives;
using AI.Geometry.Transforms;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение луча и ориентированного параллелепипеда: луч переводится в оси коробки, дальше — метод слоёв
/// <see cref="RayAabbIntersection"/>.
/// </summary>
public static class RayObbIntersection
{
    /// <summary>
    /// Отрезок параметров [Enter, Exit] луча внутри коробки (t ≥ 0) или null.
    /// </summary>
    /// <param name="origin">Начало луча.</param>
    /// <param name="direction">Направление луча.</param>
    /// <param name="center">Центр коробки.</param>
    /// <param name="halfExtents">Полуразмеры по осям коробки.</param>
    /// <param name="orientation">Единичный кватернион: поворот из осей коробки в мировые.</param>
    /// <param name="maxT">Наибольший параметр.</param>
    public static (double Enter, double Exit)? Intersect(Vector3 origin, Vector3 direction, Vector3 center, Vector3 halfExtents,
        Quaternion orientation, double maxT = double.PositiveInfinity)
    {
        Quaternion toLocal = orientation.Conjugate;
        return RayAabbIntersection.Intersect(toLocal.Rotate(origin - center), toLocal.Rotate(direction), -halfExtents, halfExtents, maxT);
    }

    /// <summary>
    /// Вычисляет параметры t входа и выхода луча из OBB. Возвращает null, если пересечения нет.
    /// </summary>
    /// <param name="ray">Луч (3D).</param>
    /// <param name="box">OBB; столбцы матрицы поворота — оси коробки.</param>
    /// <returns>(tMin, tMax) при tMin ≥ 0.</returns>
    public static (double tMin, double tMax)? Intersect(Ray ray, Obb box)
    {
        ArgumentNullException.ThrowIfNull(ray);
        ArgumentNullException.ThrowIfNull(box);
        Vector3 half = Vector3.FromVector(box.HalfExtents);
        return RayAabbIntersection.Intersect(
            Vector3.TransformTransposed(box.Rotation, Vector3.FromVector(ray.Origin) - Vector3.FromVector(box.Center)),
            Vector3.TransformTransposed(box.Rotation, Vector3.FromVector(ray.Direction)),
            -half, half);
    }
}
