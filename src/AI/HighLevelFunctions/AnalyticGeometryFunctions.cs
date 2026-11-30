using AI.DataStructs.Algebraic;
using AI.DataStructs.WithComplexElements;
using System;
using System.Collections.Generic;
using System.Linq;
using Complex = System.Numerics.Complex;

namespace AI.HighLevelFunctions;

/// <summary>
/// Аналитическая геометрия.
/// Содержит функции для работы с векторами: вычисление скалярного произведения, нормы, угла между векторами, проекции, расстояния и поворота.
/// </summary>
public static class AnalyticGeometryFunctions
{
    /// <summary>
    /// Вычисляет косинус угла между двумя векторами.
    /// </summary>
    /// <exception cref="ArgumentException">Размерности векторов должны совпадать и быть ненулевыми.</exception>
    public static double Cos(Vector vector1, Vector vector2)
    {
        EnsureSameDimensions(vector1, vector2);

        // Формула одна — BaseDist.CosineSimilarity; здесь нулевой вектор — ошибка вызова
        double cos = AI.Distances.BaseDist.CosineSimilarity(vector1, vector2);

        if (double.IsNaN(cos) && !vector1.ContainsNan() && !vector2.ContainsNan())
            throw new ArgumentException("Невозможно вычислить угол для нулевого вектора.");

        return cos;
    }

    /// <summary>
    /// Вычисляет Евклидову норму вектора.
    /// </summary>
    public static double NormVect(Vector vector)
    {
        return Math.Sqrt(Vector.Dot(vector, vector));
    }

    /// <summary>
    /// Вычисляет скалярное произведение двух векторов.
    /// </summary>
    /// <exception cref="ArgumentException">Размерности векторов должны совпадать.</exception>
    [Obsolete("Используйте Vector.Dot — единственное скалярное произведение ядра.")]
    public static double Dot(Vector vector1, Vector vector2) => Vector.Dot(vector1, vector2);

    /// <summary>
    /// Вычисляет скалярное произведение двух векторов.
    /// </summary>
    /// <exception cref="ArgumentException">Размерности векторов должны совпадать.</exception>
    public static Complex Dot(ComplexVector vector1, ComplexVector vector2)
    {
        EnsureSameDimensions(vector1, vector2);
        Complex dot = 0;
        for (int i = 0; i < vector1.Count; i++)
            dot += vector1[i] * vector2[i];

        return dot;
    }

    /// <summary>
    /// Вычисляет проекцию вектора A на вектор B.
    /// </summary>
    /// <exception cref="ArgumentException">Размерности векторов должны совпадать и B не должен быть нулевым.</exception>
    public static Vector ProjectionAtoB(Vector A, Vector B)
    {
        EnsureSameDimensions(A, B);
        double denominator = Vector.Dot(B, B);
        if (denominator == 0)
            throw new ArgumentException("Вектор B не должен быть нулевым для вычисления проекции.");
        double k = Vector.Dot(A, B) / denominator;
        return k * B;
    }

    /// <summary>
    /// Вычисляет угол между двумя векторами в радианах.
    /// </summary>
    /// <exception cref="ArgumentException">Размерности векторов должны совпадать и векторы не должны быть нулевыми.</exception>
    [Obsolete("Используйте AngleRadians: прежний арккосинус терял углы меньше 1e-8 (давал 0).")]
    public static double AngleVect(Vector vector1, Vector vector2) => AngleRadians(vector1, vector2);

    /// <summary>
    /// Угол между двумя векторами в радианах, [0; π].
    /// </summary>
    /// <exception cref="ArgumentException">Размерности векторов не совпадают или один из векторов нулевой.</exception>
    public static double AngleRadians(Vector vector1, Vector vector2)
    {
        EnsureSameDimensions(vector1, vector2);
        double angle = AngleRadians(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vector1),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vector2));
        if (double.IsNaN(angle) && !vector1.ContainsNan() && !vector2.ContainsNan())
            throw new ArgumentException("Невозможно вычислить угол для нулевого вектора.");
        return angle;
    }

    /// <summary>
    /// Угол между двумя векторами любой размерности в радианах, [0; π] — единственная формула угла во фреймворке.
    /// </summary>
    /// <remarks>
    /// Формула Кахана: θ = 2·atan2(‖â − b̂‖, ‖â + b̂‖), где â и b̂ — единичные векторы. В трёхмерном случае это то же,
    /// что atan2(|a×b|, a·b), но без векторного произведения, поэтому годится для любой размерности. В отличие от
    /// арккосинуса скалярного произведения не теряет малые углы (угол 1e-9 даёт 1e-9, а не 0) и углы около π.
    /// </remarks>
    /// <returns>Угол; NaN, если один из векторов нулевой.</returns>
    /// <exception cref="ArgumentException">Длины различаются.</exception>
    public static double AngleRadians(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
    {
        if (a.Length != b.Length)
            throw new ArgumentException("Размерности векторов не совпадают.");

        double na = Math.Sqrt(Vector.Dot(a, a)), nb = Math.Sqrt(Vector.Dot(b, b));
        if (na == 0 || nb == 0)
            return double.NaN;

        double minus = 0, plus = 0;
        for (int i = 0; i < a.Length; i++)
        {
            double u = a[i] / na, v = b[i] / nb;
            minus += (u - v) * (u - v);
            plus += (u + v) * (u + v);
        }

        return 2 * Math.Atan2(Math.Sqrt(minus), Math.Sqrt(plus));
    }

    /// <summary>
    /// Вычисляет вектор, представляющий разность координат между точками A и B.
    /// </summary>
    /// <exception cref="ArgumentException">Размерности точек должны совпадать.</exception>
    public static Vector VectorFromAToB(Vector pointA, Vector pointB)
    {
        EnsureSameDimensions(pointA, pointB);
        return pointB - pointA;
    }

    /// <summary>
    /// Вычисляет расстояние между точками A и B.
    /// </summary>
    [Obsolete("Используйте AI.Distances.BaseDist.EuclideanDistance — единственную реализацию.")]
    public static double DistanceFromAToB(Vector pointA, Vector pointB) => AI.Distances.BaseDist.EuclideanDistance(pointA, pointB);

    /// <summary>
    /// Поворачивает вектор вокруг начала координат в плоскости осей indAx1 и indAx2 против часовой стрелки
    /// (от оси indAx1 к оси indAx2): (1, 0) на +π/2 переходит в (0, 1).
    /// </summary>
    /// <param name="inp">Входной вектор (вектор-строка).</param>
    /// <param name="angl">Угол поворота в радианах.</param>
    /// <param name="indAx1">Индекс первой оси плоскости поворота.</param>
    /// <param name="indAx2">Индекс второй оси плоскости поворота.</param>
    /// <returns>Новый вектор после поворота.</returns>
    /// <exception cref="ArgumentException">Если индексы осей выходят за пределы размерности вектора.</exception>
    public static Vector VectorRotate(Vector inp, double angl, int indAx1, int indAx2)
    {
        if (indAx1 < 0 || indAx1 >= inp.Count || indAx2 < 0 || indAx2 >= inp.Count)
            throw new ArgumentException("Индексы осей находятся вне диапазона размерности вектора.");

        // Против часовой стрелки от оси indAx1 к оси indAx2, как Affine2D.Rotation и математическое соглашение
        double cos = Math.Cos(angl), sin = Math.Sin(angl);
        var rotated = inp.Clone();
        rotated[indAx1] = (cos * inp[indAx1]) - (sin * inp[indAx2]);
        rotated[indAx2] = (sin * inp[indAx1]) + (cos * inp[indAx2]);
        return rotated;
    }


    /// <summary>
    /// Вектор L2 расстояний от точек до центра фигуры 
    /// (нужен для проверки/построения правильных многомерных фигур,
    /// рассчета точек опор наибольшей площади, проверки на гиперсферу и многомерный шар)
    /// </summary>
    /// <param name="points">Точки</param>
    /// <param name="centr">Центр</param>
    public static Vector L2DistancesPoints2Center(IEnumerable<Vector> points, Vector centr)
    {
        Vector dists = points.Select(point => AI.Distances.BaseDist.EuclideanDistance(point, centr)).ToArray();
        return dists;
    }

    /// <summary>
    /// Вектор L2 расстояний от точек до центра фигуры 
    /// (нужен для проверки/построения правильных многомерных фигур,
    /// рассчета точек опор наибольшей площади, проверки на гиперсферу и многомерный шар)
    /// </summary>
    /// <param name="points">Точки</param>
    public static Vector L2DistancesPoints2Center(IEnumerable<Vector> points)
    {
        Vector centr = Vector.Mean(points.ToArray());
        Vector dists = points.Select(point => AI.Distances.BaseDist.EuclideanDistance(point, centr)).ToArray();
        return dists;
    }



    /// <summary>
    /// Проверяет, что два вектора имеют одинаковую размерность.
    /// </summary>
    /// <exception cref="ArgumentException">Если размерности не совпадают.</exception>
    private static void EnsureSameDimensions(Vector v1, Vector v2)
    {
        if (v1.Count != v2.Count)
            throw new ArgumentException("Размерности векторов не совпадают.");
    }

    /// <summary>
    /// Проверяет, что два вектора имеют одинаковую размерность.
    /// </summary>
    /// <exception cref="ArgumentException">Если размерности не совпадают.</exception>
    private static void EnsureSameDimensions(ComplexVector v1, ComplexVector v2)
    {
        if (v1.Count != v2.Count)
            throw new ArgumentException("Размерности векторов не совпадают.");
    }

    /// <summary>
    /// Проверяет, что два вектора имеют одинаковую размерность.
    /// </summary>
    /// <exception cref="ArgumentException">Если размерности не совпадают.</exception>
    private static void EnsureSameDimensions(ComplexVector v1, Vector v2)
    {
        if (v1.Count != v2.Count)
            throw new ArgumentException("Размерности векторов не совпадают.");
    }
}
