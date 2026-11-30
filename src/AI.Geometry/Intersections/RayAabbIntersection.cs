#nullable enable
using System;
using AI.Geometry.Primitives;

namespace AI.Geometry.Intersections;

/// <summary>
/// Пересечение луча и осеориентированного параллелепипеда методом слоёв — единственная реализация (OBB и дерево AABB
/// берут её).
/// </summary>
/// <remarks>
/// Луч — это точки O + t·D при t ≥ 0: коробка позади начала не пересекается, а для начала внутри коробки вход равен 0.
/// Нулевая компонента направления разбирается отдельно: луч параллелен слою и либо лежит в нём целиком (в том числе
/// на грани), либо слой не пересекает. Прежде здесь получалось 0·∞ = NaN.
/// </remarks>
public static class RayAabbIntersection
{
    /// <summary>
    /// Отрезок параметров [Enter, Exit] луча внутри коробки или null, если луч её не пересекает.
    /// </summary>
    /// <param name="origin">Начало луча.</param>
    /// <param name="direction">Направление (не обязательно единичное; параметр t измеряется в его длинах).</param>
    /// <param name="min">Минимальный угол коробки.</param>
    /// <param name="max">Максимальный угол коробки.</param>
    /// <param name="maxT">Наибольший параметр (длина луча); по умолчанию луч бесконечен.</param>
    public static (double Enter, double Exit)? Intersect(Vector3 origin, Vector3 direction, Vector3 min, Vector3 max, double maxT = double.PositiveInfinity)
    {
        double enter = 0, exit = maxT;
        return Slab(origin.X, direction.X, min.X, max.X, ref enter, ref exit)
            && Slab(origin.Y, direction.Y, min.Y, max.Y, ref enter, ref exit)
            && Slab(origin.Z, direction.Z, min.Z, max.Z, ref enter, ref exit)
            ? (enter, exit)
            : null;
    }

    /// <summary>
    /// Параметры t входа и выхода луча из AABB (2D или 3D). Возвращает null, если пересечения нет.
    /// </summary>
    /// <param name="ray">Луч.</param>
    /// <param name="box">AABB той же размерности.</param>
    /// <returns>(tMin, tMax) при tMin ≥ 0: часть луча внутри коробки.</returns>
    public static (double tMin, double tMax)? Intersect(Ray ray, Aabb box)
    {
        ArgumentNullException.ThrowIfNull(ray);
        ArgumentNullException.ThrowIfNull(box);
        return Intersect(Vector3.FromPoint(ray.Origin, nameof(ray)), Vector3.FromPoint(ray.Direction, nameof(ray)),
            Vector3.FromPoint(box.Min, nameof(box)), Vector3.FromPoint(box.Max, nameof(box)));
    }

    /// <summary>Сужает [enter, exit] до части луча внутри слоя min ≤ o + t·d ≤ max</summary>
    private static bool Slab(double o, double d, double min, double max, ref double enter, ref double exit)
    {
        if (d == 0)
            return o >= min && o <= max;

        double inverse = 1 / d;
        double t0 = (min - o) * inverse, t1 = (max - o) * inverse;
        if (t0 > t1)
            (t0, t1) = (t1, t0);

        enter = Math.Max(enter, t0);
        exit = Math.Min(exit, t1);
        return enter <= exit;
    }
}
