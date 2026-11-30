#nullable enable
using System;
using System.Collections.Generic;
using AI.Geometry.Primitives;
using AI.Geometry.Transforms;
using AI.HighLevelFunctions;
using Matrix = AI.DataStructs.Algebraic.Matrix;

namespace AI.Geometry.Fitting;

/// <summary>
/// Наложение двух наборов соответствующих точек поворотом и переносом (алгоритм Кабша) — единственная реализация
/// (Solvers.Chem и Biology совмещают структуры через неё).
/// </summary>
/// <remarks>
/// Поворот, наилучший в смысле наименьших квадратов, находится через сингулярное разложение ковариационной матрицы
/// центрированных наборов H = Σ pᵢqᵢᵀ = U·S·Vᵀ: R = V·diag(1, 1, d)·Uᵀ, d = sign det(V·Uᵀ). Поправка d запрещает
/// отражение: без неё зеркальная пара «совмещалась» бы с отклонением меньше, чем допускает поворот. Сингулярные
/// числа канона идут по убыванию, поэтому поправка ложится на направление наименьшего. Эталон —
/// <c>scipy.spatial.transform.Rotation.align_vectors</c>.
/// </remarks>
public static class RigidAlignment
{
    /// <summary>
    /// Жёсткое преобразование, переводящее <paramref name="mobile"/> как можно ближе к <paramref name="reference"/>:
    /// x ↦ R·(x − c_m) + c_r.
    /// </summary>
    /// <param name="mobile">Совмещаемые точки.</param>
    /// <param name="reference">Образец; столько же точек, i-я соответствует i-й.</param>
    /// <exception cref="ArgumentException">Числа точек различаются или их меньше трёх.</exception>
    public static RigidTransform Kabsch(IReadOnlyList<Vector3> mobile, IReadOnlyList<Vector3> reference)
    {
        ArgumentNullException.ThrowIfNull(mobile);
        ArgumentNullException.ThrowIfNull(reference);
        if (mobile.Count != reference.Count)
            throw new ArgumentException("Наборы должны содержать одинаковое число точек", nameof(reference));
        if (mobile.Count < 3)
            throw new ArgumentException("Для совмещения нужно не менее трёх точек", nameof(mobile));

        Vector3 mobileCentre = Centroid(mobile), referenceCentre = Centroid(reference);
        var covariance = new Matrix(3, 3);
        for (int i = 0; i < mobile.Count; i++)
        {
            Vector3 p = mobile[i] - mobileCentre, q = reference[i] - referenceCentre;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                    covariance[row, column] += p[row] * q[column];
            }
        }

        var (u, _, v) = SingularValueDecomposition.Decompose(covariance);
        var correction = new Matrix(3, 3);
        correction[0, 0] = 1;
        correction[1, 1] = 1;
        correction[2, 2] = LuDecomposition.Determinant(v * u.Transpose()) < 0 ? -1 : 1;

        Quaternion rotation = Quaternion.FromRotationMatrix(v * correction * u.Transpose()).Normalize;
        return new RigidTransform(rotation, referenceCentre - rotation.Rotate(mobileCentre));
    }

    /// <summary>
    /// Среднеквадратичное отклонение соответствующих точек двух наборов без совмещения.
    /// </summary>
    /// <param name="first">Первый набор.</param>
    /// <param name="second">Второй набор той же длины.</param>
    public static double Rmsd(IReadOnlyList<Vector3> first, IReadOnlyList<Vector3> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Count != second.Count)
            throw new ArgumentException("Наборы должны содержать одинаковое число точек", nameof(second));
        if (first.Count == 0)
            throw new ArgumentException("Наборы пусты", nameof(first));

        double sum = 0;
        for (int i = 0; i < first.Count; i++)
            sum += (first[i] - second[i]).LengthSquared;

        return Math.Sqrt(sum / first.Count);
    }

    /// <summary>Центр набора точек (среднее)</summary>
    /// <param name="points">Непустой набор.</param>
    public static Vector3 Centroid(IReadOnlyList<Vector3> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
            throw new ArgumentException("Набор пуст", nameof(points));

        Vector3 sum = Vector3.Zero;
        for (int i = 0; i < points.Count; i++)
            sum += points[i];

        return sum / points.Count;
    }
}
