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
    /// Оценивает гомографию по 4 парам точек-соответствий (DLT, решение системы 8×8 методом Гаусса).
    /// </summary>
    public static Homography EstimateDLT(Vector[] src, Vector[] dst)
    {
        if (src.Length < 4 || dst.Length < 4)
            throw new ArgumentException("Необходимо минимум 4 пары точек.");

        int n = Math.Min(src.Length, 4);
        var A = new double[2 * n, 9];

        for (int i = 0; i < n; i++)
        {
            double sx = src[i][0], sy = src[i][1];
            double dx = dst[i][0], dy = dst[i][1];

            int r1 = 2 * i, r2 = 2 * i + 1;
            A[r1, 0] = -sx; A[r1, 1] = -sy; A[r1, 2] = -1;
            A[r1, 6] = dx * sx; A[r1, 7] = dx * sy; A[r1, 8] = dx;

            A[r2, 3] = -sx; A[r2, 4] = -sy; A[r2, 5] = -1;
            A[r2, 6] = dy * sx; A[r2, 7] = dy * sy; A[r2, 8] = dy;
        }

        var h = SolveHomogeneous8(A, 2 * n, 9);

        var m = new Matrix(3, 3);
        m[0, 0] = h[0]; m[0, 1] = h[1]; m[0, 2] = h[2];
        m[1, 0] = h[3]; m[1, 1] = h[4]; m[1, 2] = h[5];
        m[2, 0] = h[6]; m[2, 1] = h[7]; m[2, 2] = h[8];
        return new Homography(m);
    }

    private static double[] SolveHomogeneous8(double[,] A, int rows, int cols)
    {
        _ = rows;
        Matrix AtA = new Matrix(A).Gram();

        // Фиксируем h[8] = 1 и решаем систему 8×8 каноном LU ядра; вырожденная конфигурация точек — исключение
        var b = new Vector(8);
        var M8 = new Matrix(8, 8);
        for (int i = 0; i < 8; i++)
        {
            for (int j = 0; j < 8; j++)
                M8[i, j] = AtA[i, j];
            b[i] = -AtA[i, cols - 1];
        }

        Vector x = LuDecomposition.Solve(M8, b);
        var result = new double[9];
        for (int i = 0; i < 8; i++) result[i] = x[i];
        result[8] = 1;
        return result;
    }
}
