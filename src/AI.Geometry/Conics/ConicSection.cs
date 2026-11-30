using System;
using System.Collections.Generic;
using AI.Geometry.Numerics;
using AI.Geometry.Primitives;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Conics;

/// <summary>
/// Тип конического сечения.
/// </summary>
public enum ConicType
{
    /// <summary>Окружность.</summary>
    Circle,
    /// <summary>Эллипс.</summary>
    Ellipse,
    /// <summary>Парабола.</summary>
    Parabola,
    /// <summary>Гипербола.</summary>
    Hyperbola,
    /// <summary>Вырожденное сечение.</summary>
    Degenerate
}

/// <summary>
/// Коническое сечение: Ax² + Bxy + Cy² + Dx + Ey + F = 0.
/// </summary>
public class ConicSection
{
    /// <summary>Коэффициент при x².</summary>
    public double A { get; }
    /// <summary>Коэффициент при xy.</summary>
    public double B { get; }
    /// <summary>Коэффициент при y².</summary>
    public double C { get; }
    /// <summary>Коэффициент при x.</summary>
    public double D { get; }
    /// <summary>Коэффициент при y.</summary>
    public double E { get; }
    /// <summary>Свободный член.</summary>
    public double F { get; }

    /// <summary>
    /// Создаёт коническое сечение по шести коэффициентам.
    /// </summary>
    public ConicSection(double a, double b, double c, double d, double e, double f)
    {
        A = a; B = b; C = c; D = d; E = e; F = f;
    }

    /// <summary>
    /// Классифицирует коническое сечение по дискриминанту B²-4AC и определителю матрицы 3×3.
    /// </summary>
    /// <remarks>
    /// Оба признака сравниваются с нулём относительно масштаба коэффициентов, поэтому классификация не зависит от
    /// умножения уравнения на число и от размера фигуры: определитель — с произведением норм строк матрицы (граница
    /// Адамара), дискриминант — с B² + 4|AC|. Прежде абсолютный порог 1e-12 делал «вырожденными» окружность радиуса
    /// 1e-7 и любой эллипс с a·b больше 10⁶.
    /// </remarks>
    public ConicType Classify()
    {
        double disc = B * B - 4 * A * C;

        // Определитель матрицы 3×3 [[A, B/2, D/2], [B/2, C, E/2], [D/2, E/2, F]]
        double det33 = A * (C * F - E * E / 4.0)
                     - B / 2.0 * (B / 2.0 * F - E * D / 4.0)
                     + D / 2.0 * (B / 2.0 * E / 2.0 - C * D / 2.0);
        double hadamard = RowNorm(A, B / 2, D / 2) * RowNorm(B / 2, C, E / 2) * RowNorm(D / 2, E / 2, F);

        if (Eps.IsDegenerate(det33, hadamard))
            return ConicType.Degenerate;

        if (Eps.IsDegenerate(disc, B * B + 4 * Math.Abs(A * C)))
            return ConicType.Parabola;

        if (disc < 0)
        {
            double scale = Math.Max(Math.Abs(A), Math.Abs(C));
            if (Eps.IsNegligible(A - C, scale) && Eps.IsNegligible(B, scale))
                return ConicType.Circle;
            return ConicType.Ellipse;
        }

        return ConicType.Hyperbola;
    }

    private static double RowNorm(double a, double b, double c) => Math.Sqrt((a * a) + (b * b) + (c * c));

    /// <summary>
    /// Параметрическая выборка n точек для визуализации.
    /// </summary>
    public Vector[] Sample(int n)
    {
        var type = Classify();

        switch (type)
        {
            case ConicType.Circle:
            case ConicType.Ellipse:
                return SampleElliptic(n);
            case ConicType.Parabola:
                return SampleParametric(n, -10, 10);
            case ConicType.Hyperbola:
                return SampleParametric(n, -10, 10);
            default:
                return SampleParametric(n, -10, 10);
        }
    }

    /// <summary>
    /// Создаёт коническое сечение из эллипса.
    /// </summary>
    public static ConicSection FromEllipse(Ellipse e)
    {
        double cos = Math.Cos(e.Angle), sin = Math.Sin(e.Angle);
        double a2 = e.A * e.A, b2 = e.B * e.B;
        double cos2 = cos * cos, sin2 = sin * sin;

        double A = cos2 / a2 + sin2 / b2;
        double B = 2 * cos * sin * (1.0 / a2 - 1.0 / b2);
        double C = sin2 / a2 + cos2 / b2;
        double D = -2 * A * e.Center[0] - B * e.Center[1];
        double E = -B * e.Center[0] - 2 * C * e.Center[1];
        double F = A * e.Center[0] * e.Center[0] + B * e.Center[0] * e.Center[1]
                   + C * e.Center[1] * e.Center[1] - 1;

        return new ConicSection(A, B, C, D, E, F);
    }

    /// <summary>
    /// Создаёт коническое сечение из окружности.
    /// </summary>
    public static ConicSection FromCircle(Circle c)
    {
        double cx = c.Center[0], cy = c.Center[1], r = c.Radius;
        return new ConicSection(1, 0, 1, -2 * cx, -2 * cy, cx * cx + cy * cy - r * r);
    }

    private Vector[] SampleElliptic(int n)
    {
        // Переводим во внутренний эллипс
        double cx, cy, angle, semiA, semiB;
        ToCanonicalEllipse(out cx, out cy, out angle, out semiA, out semiB);

        var result = new Vector[n];
        for (int i = 0; i < n; i++)
        {
            double theta = 2 * Math.PI * i / n;
            double x = semiA * Math.Cos(theta);
            double y = semiB * Math.Sin(theta);
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            result[i] = new Vector(new[] { cx + x * cos - y * sin, cy + x * sin + y * cos });
        }
        return result;
    }

    private void ToCanonicalEllipse(out double cx, out double cy, out double angle,
        out double semiA, out double semiB)
    {
        angle = 0.5 * Math.Atan2(B, A - C);
        double cos = Math.Cos(angle), sin = Math.Sin(angle);

        double A2 = A * cos * cos + B * cos * sin + C * sin * sin;
        double C2 = A * sin * sin - B * cos * sin + C * cos * cos;
        double D2 = D * cos + E * sin;
        double E2 = -D * sin + E * cos;
        double F2 = F;

        cx = -D2 / (2 * A2);
        cy = -E2 / (2 * C2);
        double rhs = -F2 + A2 * cx * cx + C2 * cy * cy;

        semiA = Math.Sqrt(Math.Abs(rhs / A2));
        semiB = Math.Sqrt(Math.Abs(rhs / C2));

        double cxR = cx * cos - cy * sin;
        double cyR = cx * sin + cy * cos;
        cx = cxR;
        cy = cyR;
    }

    /// <summary>
    /// Точки кривой при x из [tMin, tMax]: корни y уравнения при каждом x (оба, если их два), сначала верхняя ветвь,
    /// затем нижняя; x без вещественного y пропускаются. При C = 0 уравнение по y линейное (парабола y = x²).
    /// </summary>
    private Vector[] SampleParametric(int n, double tMin, double tMax)
    {
        var upper = new List<Vector>(n);
        var lower = new List<Vector>(n);
        double quadratic = Math.Max(Math.Max(Math.Abs(A), Math.Abs(B)), Math.Abs(C));
        for (int i = 0; i < n; i++)
        {
            double t = n == 1 ? tMin : tMin + (tMax - tMin) * i / (n - 1);
            // Cy² + (Bt + E)y + (At² + Dt + F) = 0 при x = t
            double qa = C;
            double qb = B * t + E;
            double qc = A * t * t + D * t + F;
            if (Eps.IsNegligible(qa, quadratic))
            {
                if (qb != 0)
                    upper.Add(new Vector(t, -qc / qb));
                continue;
            }

            double disc = qb * qb - 4 * qa * qc;
            if (disc < 0)
                continue;

            // Устойчивая форма корней: без вычитания близких чисел
            double q = -0.5 * (qb + Math.CopySign(Math.Sqrt(disc), qb));
            double y1 = q / qa, y2 = q != 0 ? qc / q : y1;
            upper.Add(new Vector(t, Math.Max(y1, y2)));
            if (y1 != y2)
                lower.Add(new Vector(t, Math.Min(y1, y2)));
        }

        lower.Reverse();
        upper.AddRange(lower);
        return upper.ToArray();
    }
}
