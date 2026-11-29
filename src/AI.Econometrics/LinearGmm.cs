using System;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;

namespace AI.Econometrics;

/// <summary>
/// Линейный обобщённый метод моментов — единственное решение для двухшагового МНК, двухшагового ОММ и
/// разностного ОММ Ареллано — Бонда.
/// </summary>
/// <remarks>
/// <para>
/// Оценка минимизирует квадратичную форму моментов gᵀ·S⁻¹·g, g = Zᵀ(y − Xβ):
/// β = (XᵀZ·S⁻¹·ZᵀX)⁻¹·XᵀZ·S⁻¹·Zᵀy. Оценщики отличаются только матрицей S: у 2МНК S = ZᵀZ, у второго шага ОММ
/// S = Σ uᵢ²·zᵢzᵢᵀ, у Ареллано — Бонда S = ZᵀHZ с матрицей ковариаций разностей H. Прежде решение было записано
/// четыре раза (две копии в инструментальных переменных, одна в динамической панели, одна во внутренней подложке
/// экономики).
/// </para>
/// <para>
/// S и «хлеб» XᵀZ·S⁻¹·ZᵀX симметричны и положительно определены при инструментах полного ранга и
/// идентифицированной модели, поэтому раскладываются по Холецкому; обратные нужны сами (ковариации, сэндвич,
/// статистики Саргана и Хансена) и строятся по множителям один раз.
/// </para>
/// </remarks>
internal static class LinearGmm
{
    /// <summary>Решение линейного ОММ.</summary>
    /// <param name="Beta">Оценки коэффициентов.</param>
    /// <param name="BreadInverse">(XᵀZ·S⁻¹·ZᵀX)⁻¹ — ковариация без множителя.</param>
    /// <param name="WeightInverse">S⁻¹ — весовая матрица моментов.</param>
    /// <param name="Projection">XᵀZ·S⁻¹; у 2МНК это Πᵀ — коэффициенты первых ступеней.</param>
    /// <param name="MomentsByRegressors">ZᵀX.</param>
    /// <param name="Residuals">Остатки y − Xβ по фактическим регрессорам.</param>
    /// <param name="Criterion">Минимум квадратичной формы ĝᵀ·S⁻¹·ĝ.</param>
    internal sealed record Solution(
        Vector Beta, Matrix BreadInverse, Matrix WeightInverse, Matrix Projection, Matrix MomentsByRegressors,
        Vector Residuals, double Criterion);

    /// <summary>Решает задачу линейного ОММ с матрицей моментов <paramref name="moments"/> (S).</summary>
    /// <param name="x">Регрессоры n×k.</param>
    /// <param name="z">Инструменты n×m, m ≥ k.</param>
    /// <param name="y">Отклик.</param>
    /// <param name="moments">S, m×m.</param>
    /// <param name="singularMoments">Текст отказа при вырожденной S.</param>
    /// <param name="notIdentified">Текст отказа при вырожденном «хлебе».</param>
    /// <param name="parameterName">Имя параметра вызывающего метода для исключения.</param>
    /// <exception cref="ArgumentException">S или «хлеб» не положительно определены.</exception>
    internal static Solution Solve(
        Matrix x, Matrix z, Vector y, Matrix moments, string singularMoments, string notIdentified, string parameterName)
    {
        if (!CholeskyDecomposition.TryDecompose(moments, out Matrix weightFactor))
            throw new ArgumentException(singularMoments, parameterName);

        Matrix weightInverse = CholeskyDecomposition.InverseFromFactor(weightFactor);

        Matrix ztx = z.Transpose() * x;
        Vector zty = z.TransposeMultiply(y);

        Matrix projection = ztx.Transpose() * weightInverse;
        Matrix bread = projection * ztx;

        if (!CholeskyDecomposition.TryDecompose(bread, out Matrix breadFactor))
            throw new ArgumentException(notIdentified, parameterName);

        Vector beta = CholeskyDecomposition.SolveFactored(breadFactor, projection.MulMatrOnVectColumn(zty));
        Matrix breadInverse = CholeskyDecomposition.InverseFromFactor(breadFactor);

        Vector fitted = x.MulMatrOnVectColumn(beta);
        var residuals = new Vector(y.Count);
        for (int i = 0; i < y.Count; i++) residuals[i] = y[i] - fitted[i];

        double criterion = weightInverse.QuadraticForm(z.TransposeMultiply(residuals));

        return new Solution(beta, breadInverse, weightInverse, projection, ztx, residuals, criterion);
    }
}
