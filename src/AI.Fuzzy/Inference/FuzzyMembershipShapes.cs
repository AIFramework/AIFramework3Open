using System;

namespace AI.Fuzzy.Inference;

/// <summary>
/// Типовые функции принадлежности для фаззификации на универсуме.
/// </summary>
public static class FuzzyMembershipShapes
{
    /// <summary>
    /// Треугольная функция принадлежности: носитель [a, c], вершина в b.
    /// </summary>
    /// <remarks>
    /// Плечо (a = b или b = c) — вершина на краю носителя, и принадлежность в ней 1. Прежде проверка края шла
    /// раньше проверки вершины, и в вершине плеча выходил 0.
    /// </remarks>
    public static double Triangular(double x, double a, double b, double c)
    {
        if (x == b) return 1;
        if (x <= a || x >= c) return 0;
        if (x < b) return (x - a) / (b - a);
        return (c - x) / (c - b);
    }

    /// <summary>
    /// Трапециевидная функция принадлежности: плато [b, c], скаты [a,b] и [c,d].
    /// </summary>
    /// <remarks>Плечо (a = b или c = d) — плато доходит до края носителя, принадлежность на краю 1 (прежде 0).</remarks>
    public static double Trapezoidal(double x, double a, double b, double c, double d)
    {
        if (x >= b && x <= c) return 1;
        if (x <= a || x >= d) return 0;
        if (x < b) return (x - a) / (b - a);
        return (d - x) / (d - c);
    }
}
