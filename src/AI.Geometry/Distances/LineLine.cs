#nullable enable
using System;
using AI.Geometry.Numerics;
using AI.Geometry.Primitives;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Distances;

/// <summary>
/// Расстояние и ближайшие точки двух прямых в 3D (скрещивающиеся прямые).
/// </summary>
/// <remarks>
/// Прямые считаются параллельными, если |a×b|² не больше (<see cref="Eps.Roundoff"/>·|a|·|b|)² — относительно длин
/// направлений, а не абсолютным порогом (прежний 1e-20 принимал за параллельные скрещивающиеся под 90° прямые с
/// направлениями длины 1e-6).
/// </remarks>
public static class LineLine
{
    /// <summary>
    /// Параметры s, t ближайших точек P + s·u и Q + t·v двух прямых; у параллельных s = 0.
    /// </summary>
    /// <param name="p">Точка первой прямой.</param>
    /// <param name="u">Направление первой (ненулевое).</param>
    /// <param name="q">Точка второй прямой.</param>
    /// <param name="v">Направление второй (ненулевое).</param>
    public static (double S, double T) ClosestParameters(Vector3 p, Vector3 u, Vector3 q, Vector3 v)
    {
        Vector3 w0 = p - q;
        double uu = u.Dot(u), vv = v.Dot(v), uv = u.Dot(v);
        double du = u.Dot(w0), dv = v.Dot(w0);
        double denominator = (uu * vv) - (uv * uv);

        if (Parallel(u, v))
            return (0, dv / vv);

        return (((uv * dv) - (vv * du)) / denominator, ((uu * dv) - (uv * du)) / denominator);
    }

    /// <summary>
    /// Ближайшие точки двух прямых.
    /// </summary>
    /// <param name="p">Точка первой прямой.</param>
    /// <param name="u">Направление первой.</param>
    /// <param name="q">Точка второй прямой.</param>
    /// <param name="v">Направление второй.</param>
    public static (Vector3 OnA, Vector3 OnB) ClosestPoints(Vector3 p, Vector3 u, Vector3 q, Vector3 v)
    {
        var (s, t) = ClosestParameters(p, u, q, v);
        return (p + (u * s), q + (v * t));
    }

    /// <summary>
    /// Минимальное расстояние между двумя прямыми.
    /// </summary>
    /// <param name="p">Точка первой прямой.</param>
    /// <param name="u">Направление первой.</param>
    /// <param name="q">Точка второй прямой.</param>
    /// <param name="v">Направление второй.</param>
    public static double Distance(Vector3 p, Vector3 u, Vector3 q, Vector3 v)
    {
        var (onA, onB) = ClosestPoints(p, u, q, v);
        return onA.DistanceTo(onB);
    }

    /// <summary>
    /// Минимальное расстояние между двумя прямыми в 3D.
    /// </summary>
    /// <param name="a">Первая прямая.</param>
    /// <param name="b">Вторая прямая.</param>
    public static double Distance(Line3D a, Line3D b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return Distance(Vector3.FromVector(a.Point), Vector3.FromVector(a.Direction), Vector3.FromVector(b.Point), Vector3.FromVector(b.Direction));
    }

    /// <summary>
    /// Ближайшие точки на двух прямых.
    /// </summary>
    /// <param name="a">Первая прямая.</param>
    /// <param name="b">Вторая прямая.</param>
    public static (Vector onA, Vector onB) ClosestPoints(Line3D a, Line3D b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var (onA, onB) = ClosestPoints(Vector3.FromVector(a.Point), Vector3.FromVector(a.Direction), Vector3.FromVector(b.Point), Vector3.FromVector(b.Direction));
        return (onA.ToVector(), onB.ToVector());
    }

    private static bool Parallel(Vector3 u, Vector3 v) => Eps.IsDegenerate(u.Cross(v).Length, u.Length * v.Length);
}
