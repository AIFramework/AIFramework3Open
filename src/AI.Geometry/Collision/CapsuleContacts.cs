#nullable enable
using System;
using AI.Geometry.Numerics;
using System.Collections.Generic;
using AI.Geometry.Distances;
using AI.Geometry.Primitives;

namespace AI.Geometry.Collision;

/// <summary>
/// Касания капсулы. Капсула это осевой отрезок, раздутый на радиус, поэтому касание сводится к ближайшим точкам
/// осевого отрезка и другой формы: дальше они касаются как шары. Параллельные капсулы и капсула, лежащая на грани
/// коробки, дают две точки по краям общего участка
/// </summary>
public static class CapsuleContacts
{
    /// <summary>Допуск перекрытия отрезков и антипараллельности грани (параметр этого алгоритма, в долях единицы).</summary>
    private const double OverlapTolerance = 1e-9;

    /// <summary>Касание капсулы с шаром. Нормаль от капсулы к шару</summary>
    /// <param name="capsule">Капсула</param>
    /// <param name="sphere">Шар</param>
    public static ContactManifold CapsuleSphere(CapsuleShape capsule, SphereShape sphere)
    {
        ArgumentNullException.ThrowIfNull(capsule);
        ArgumentNullException.ThrowIfNull(sphere);
        var closest = PointSegment.ClosestPoint(sphere.Center, capsule.Start, capsule.End);
        return SphereContacts.Pair(closest, capsule.Radius, sphere.Center, sphere.Radius, capsule.Pose.AxisZ.OrthonormalBasis().E1, 0);
    }

    /// <summary>Касание двух капсул. Нормаль от A к B</summary>
    /// <param name="a">Первая капсула</param>
    /// <param name="b">Вторая капсула</param>
    public static ContactManifold CapsuleCapsule(CapsuleShape a, CapsuleShape b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var (directionA, directionB) = (a.End - a.Start, b.End - b.Start);
        var cross = directionA.Cross(directionB);
        var fallback = cross.LengthSquared > 0 ? cross.Normalized : a.Pose.AxisZ.OrthonormalBasis().E1;
        var (s, t, _, _) = SegmentSegment.ClosestPoints(a.Start, a.End, b.Start, b.End);
        var single = SphereContacts.Pair(a.Start + (directionA * s), a.Radius, b.Start + (directionB * t), b.Radius, fallback, 0);
        double lengthA = directionA.LengthSquared, lengthB = directionB.LengthSquared;
        if (!single.HasContact || lengthA == 0 || lengthB == 0 || cross.LengthSquared > Eps.NearParallel * lengthA * lengthB)
            return single;

        // Параллельные оси: концы общего участка
        double t0 = (b.Start - a.Start).Dot(directionA) / lengthA, t1 = (b.End - a.Start).Dot(directionA) / lengthA;
        double low = Math.Max(0, Math.Min(t0, t1)), high = Math.Min(1, Math.Max(t0, t1));
        if (high - low <= OverlapTolerance)
            return single;

        var points = new List<ContactPoint>();
        foreach (var (along, id) in new[] { (low, 1), (high, 2) })
        {
            var onA = a.Start + (directionA * along);
            var pair = SphereContacts.Pair(onA, a.Radius, PointSegment.ClosestPoint(onA, b.Start, b.End), b.Radius, single.Normal, id);
            if (pair.HasContact)
                points.Add(pair.Points[0]);
        }

        return points.Count == 0 ? single : new ContactManifold(single.Normal, single.Depth, points);
    }

    /// <summary>
    /// Касание капсулы с коробкой: ближайшие точки осевого отрезка и коробки ищутся GJK, для коробки он сходится за
    /// конечное число шагов. Если ближайшая точка на грани коробки, осевой отрезок обрезается боковыми плоскостями
    /// грани, и концы обрезка ниже поверхности капсулы дают до двух точек. Если осевой отрезок входит в коробку,
    /// глубину дает EPA. Нормаль от капсулы к коробке
    /// </summary>
    /// <param name="capsule">Капсула</param>
    /// <param name="box">Коробка</param>
    public static ContactManifold CapsuleBox(CapsuleShape capsule, BoxShape box)
    {
        ArgumentNullException.ThrowIfNull(capsule);
        ArgumentNullException.ThrowIfNull(box);
        double radius = capsule.Radius;
        var (distance, onA, onB) = Gjk.Distance(capsule with { Radius = 0 }, box);
        if (distance >= radius)
            return ContactManifold.Empty;
        if (Eps.IsNegligible(distance, radius + box.HalfExtents.Length))
            return Epa.Penetration(capsule, box);

        var normal = (onB - onA) / distance;
        double depth = radius - distance;
        var single = new ContactManifold(normal, depth, [new ContactPoint((onA + (normal * radius) + onB) / 2, depth, 0)]);

        // Грань коробки, обращенная к капсуле
        int k = 0;
        for (int axis = 1; axis < 3; axis++)
        {
            if (Math.Abs(box.Pose.Axis(axis).Dot(normal)) > Math.Abs(box.Pose.Axis(k).Dot(normal)))
                k = axis;
        }

        var faceOut = box.Pose.Axis(k) * (box.Pose.Axis(k).Dot(normal) > 0 ? -1 : 1);
        if (faceOut.Dot(normal) > -1 + OverlapTolerance)
            return single;

        var direction = capsule.End - capsule.Start;
        double low = 0, high = 1;
        foreach (int side in new[] { (k + 1) % 3, (k + 2) % 3 })
        {
            var axis = box.Pose.Axis(side);
            double half = box.HalfExtents[side], center = box.Center.Dot(axis);
            ClipSegment(capsule.Start.Dot(axis) - center - half, direction.Dot(axis), ref low, ref high);
            ClipSegment(-capsule.Start.Dot(axis) + center - half, -direction.Dot(axis), ref low, ref high);
        }

        if (high - low <= OverlapTolerance)
            return single;

        var faceCenter = box.Center + (faceOut * box.HalfExtents[k]);
        var points = new List<ContactPoint>();
        foreach (var (along, id) in new[] { (low, 1), (high, 2) })
        {
            var point = capsule.Start + (direction * along);
            double height = (point - faceCenter).Dot(faceOut);
            if (radius - height > 0)
                points.Add(new ContactPoint(point - (faceOut * ((radius + height) / 2)), radius - height, id));
        }

        return points.Count == 0 ? single : new ContactManifold(-faceOut, depth, points);
    }

    /// <summary>Сужает отрезок параметров [low, high] до части, где value + slope·t ≤ 0</summary>
    private static void ClipSegment(double value, double slope, ref double low, ref double high)
    {
        if (slope == 0)
        {
            if (value > 0)
                (low, high) = (1, 0);
            return;
        }

        double root = -value / slope;
        if (slope > 0)
            high = Math.Min(high, root);
        else
            low = Math.Max(low, root);
    }
}
