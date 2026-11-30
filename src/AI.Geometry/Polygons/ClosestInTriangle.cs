using System;
using AI.Geometry.Distances;
using AI.Geometry.Primitives;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Polygons;

/// <summary>
/// Ближайшая точка в 2D-треугольнике к заданной точке.
/// </summary>
[Obsolete("Используйте PointTriangle.ClosestPoint — единственную ближайшую точку треугольника (2D и 3D).")]
public static class ClosestInTriangle
{
    /// <summary>
    /// Ближайшая точка на треугольнике (или внутри него) к точке p (2D).
    /// </summary>
    /// <param name="p">Точка.</param>
    /// <param name="a">Первая вершина.</param>
    /// <param name="b">Вторая вершина.</param>
    /// <param name="c">Третья вершина.</param>
    public static Vector ClosestPoint(Vector p, Vector a, Vector b, Vector c) => PointTriangle.ClosestPoint(p, new Triangle(a, b, c));
}
