using System;
using AI.Geometry.Numerics;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Polygons;

/// <summary>
/// Ориентация тройки точек на плоскости.
/// </summary>
[Obsolete("Используйте RobustPredicates.Orient2D — единственный предикат ориентации (точный; прежний порог 10⁻¹⁰ " +
          "считал коллинеарной тройку со сторонами 10⁻⁶).")]
public static class Orientation2D
{
    /// <summary>
    /// Определяет ориентацию тройки точек: +1 (CCW), -1 (CW), 0 (коллинеарны).
    /// </summary>
    /// <param name="a">Первая точка.</param>
    /// <param name="b">Вторая точка.</param>
    /// <param name="c">Третья точка.</param>
    public static int Orient(Vector a, Vector b, Vector c) => RobustPredicates.Orient2D(a, b, c);
}
