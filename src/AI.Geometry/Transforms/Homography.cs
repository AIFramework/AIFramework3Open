using AI.Geometry.Numerics;
using System;
using AI.HighLevelFunctions;
using Vector = AI.DataStructs.Algebraic.Vector;
using Matrix = AI.DataStructs.Algebraic.Matrix;

namespace AI.Geometry.Transforms;

/// <summary>
/// Проективное преобразование (гомография) на плоскости, хранит матрицу 3×3.
/// </summary>
public class Homography
{
    /// <summary>
    /// Матрица гомографии 3×3.
    /// </summary>
    public Matrix M { get; }

    /// <summary>
    /// Создаёт гомографию из матрицы 3×3.
    /// </summary>
    public Homography(Matrix m) { M = m; }

    /// <summary>
    /// Применяет проективное преобразование к 2D-точке.
    /// </summary>
    public Vector Apply(Vector point2d)
    {
        double x = M[0, 0] * point2d[0] + M[0, 1] * point2d[1] + M[0, 2];
        double y = M[1, 0] * point2d[0] + M[1, 1] * point2d[1] + M[1, 2];
        double w = M[2, 0] * point2d[0] + M[2, 1] * point2d[1] + M[2, 2];
        return new Vector(new[] { x / w, y / w });
    }

    /// <summary>
    /// Оценивает гомографию по всем парам точек-соответствий (DLT с нормировкой Хартли, решение — сингулярный вектор).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Точки обоих наборов переносятся в центр тяжести и масштабируются к среднему расстоянию √2 (нормировка Хартли),
    /// система DLT по всем n ≥ 4 парам решается сингулярным разложением канона <see cref="SingularValueDecomposition"/>:
    /// h — правый сингулярный вектор наименьшего сингулярного числа, затем нормировка снимается и M[2, 2] = 1.
    /// </para>
    /// <para>
    /// Прежде использовались только первые четыре пары (n = min(длина, 4)), а система решалась нормальными уравнениями с
    /// h₈ = 1: результат по 8 парам побитово совпадал с результатом по 4, лишние соответствия молча отбрасывались.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">Меньше четырёх пар или наборы разной длины.</exception>
    public static Homography EstimateDLT(Vector[] src, Vector[] dst)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(dst);
        if (src.Length < 4 || dst.Length < 4)
            throw new ArgumentException("Необходимо минимум 4 пары точек.");
        if (src.Length != dst.Length)
            throw new ArgumentException($"Наборы точек разной длины: {src.Length} и {dst.Length}.");

        int n = src.Length;
        Matrix ts = Normalization(src), td = Normalization(dst);

        // Строк не меньше девяти: нулевые строки не меняют ядро, а SVD получает «высокую» матрицу
        var a = new Matrix(Math.Max(2 * n, 9), 9);

        for (int i = 0; i < n; i++)
        {
            (double sx, double sy) = Transform(ts, src[i]);
            (double dx, double dy) = Transform(td, dst[i]);

            int r1 = 2 * i, r2 = (2 * i) + 1;
            a[r1, 0] = -sx; a[r1, 1] = -sy; a[r1, 2] = -1;
            a[r1, 6] = dx * sx; a[r1, 7] = dx * sy; a[r1, 8] = dx;

            a[r2, 3] = -sx; a[r2, 4] = -sy; a[r2, 5] = -1;
            a[r2, 6] = dy * sx; a[r2, 7] = dy * sy; a[r2, 8] = dy;
        }

        // Сингулярные числа отсортированы по убыванию: последний столбец V — решение
        (_, double[] sigma, Matrix v) = SingularValueDecomposition.Decompose(a);
        if (sigma.Length < 9 || sigma[7] <= Eps.Accumulated * sigma[0])
            throw new ArgumentException("Вырожденная конфигурация точек: гомография не определена.");

        var normalized = new Matrix(3, 3);
        for (int k = 0; k < 9; k++) normalized[k / 3, k % 3] = v[k, 8];

        // Снятие нормировки: M = T_dst⁻¹ · Ĥ · T_src
        Matrix m = Inverse(td) * normalized * ts;
        double scale = m[2, 2];
        if (Math.Abs(scale) < Eps.Tiny)
            throw new ArgumentException("Гомография переводит начало координат в бесконечность: M[2, 2] = 0.");

        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) m[i, j] /= scale;

        return new Homography(m);
    }

    /// <summary>Нормировка Хартли: перенос в центр тяжести и масштаб к среднему расстоянию √2.</summary>
    private static Matrix Normalization(Vector[] points)
    {
        double cx = 0, cy = 0;
        foreach (Vector p in points) { cx += p[0]; cy += p[1]; }
        cx /= points.Length; cy /= points.Length;

        double mean = 0;
        foreach (Vector p in points) mean += Math.Sqrt(((p[0] - cx) * (p[0] - cx)) + ((p[1] - cy) * (p[1] - cy)));
        mean /= points.Length;

        double s = mean > 0 ? Math.Sqrt(2) / mean : 1;
        var t = new Matrix(3, 3);
        t[0, 0] = s; t[0, 2] = -s * cx;
        t[1, 1] = s; t[1, 2] = -s * cy;
        t[2, 2] = 1;
        return t;
    }

    private static (double X, double Y) Transform(Matrix t, Vector p) =>
        ((t[0, 0] * p[0]) + t[0, 2], (t[1, 1] * p[1]) + t[1, 2]);

    /// <summary>Обратная к матрице нормировки (масштаб и перенос) — в закрытой форме.</summary>
    private static Matrix Inverse(Matrix t)
    {
        double s = t[0, 0];
        var inverse = new Matrix(3, 3);
        inverse[0, 0] = 1 / s; inverse[0, 2] = -t[0, 2] / s;
        inverse[1, 1] = 1 / s; inverse[1, 2] = -t[1, 2] / s;
        inverse[2, 2] = 1;
        return inverse;
    }
}
