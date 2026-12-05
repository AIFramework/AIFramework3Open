#nullable enable
using AI.DataStructs.Algebraic;
using AI.Extensions;
using AI.SignalProcessing;
using System;

namespace AI.Statistics;

/// <summary>Итог регрессии с штрафом L1/L2 (эластичная сеть).</summary>
/// <param name="Intercept">Свободный член (не штрафуется).</param>
/// <param name="Coefficients">Коэффициенты при признаках.</param>
/// <param name="Iterations">Число проходов координатного спуска.</param>
/// <param name="Converged">Достигнут ли порог по зазору двойственности.</param>
public sealed record ElasticNetFit(double Intercept, Vector Coefficients, int Iterations, bool Converged);

/// <summary>
/// Регуляризация L1/L2 линейной модели — единственный дом понятия (реестр № 75): эластичная сеть координатным
/// спуском и субградиент штрафа для своих спусков.
/// </summary>
/// <remarks>
/// <para>
/// Целевая функция — как у <c>sklearn.linear_model.ElasticNet</c>:
/// (1/2n)·‖y − b − Xw‖² + α·ρ·‖w‖₁ + α·(1 − ρ)/2·‖w‖², где ρ — доля L1 (<c>l1_ratio</c>). Свободный член не
/// штрафуется (данные центрируются). Алгоритм — циклический координатный спуск с мягким порогом и остановкой по
/// зазору двойственности (тот же, что в sklearn), поэтому коэффициенты совпадают со sklearn при равном допуске.
/// </para>
/// <para>
/// ρ = 0 — гребень (для него точнее и быстрее <see cref="OrdinaryLeastSquares"/> с <c>Ridge</c>), ρ = 1 — лассо.
/// </para>
/// </remarks>
public static class ElasticNet
{
    /// <summary>Подгонка эластичной сети.</summary>
    /// <param name="design">Признаки: строки — наблюдения, столбцы — признаки (без столбца единиц).</param>
    /// <param name="response">Отклик.</param>
    /// <param name="alpha">Сила штрафа α ≥ 0.</param>
    /// <param name="l1Ratio">Доля L1 ρ ∈ [0; 1].</param>
    /// <param name="tolerance">Допуск по зазору двойственности относительно ‖y − ȳ‖² (как <c>tol</c> sklearn).</param>
    /// <param name="maxIterations">Предел проходов по всем координатам.</param>
    /// <returns>Свободный член, коэффициенты и признак сходимости (не сошлось — <see cref="ElasticNetFit.Converged"/> = false, не исключение).</returns>
    public static ElasticNetFit Fit(Matrix design, Vector response, double alpha, double l1Ratio = 0.5, double tolerance = 1e-4, int maxIterations = 1000)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(response);
        int n = design.Height, p = design.Width;

        if (response.Count != n) throw new ArgumentException($"Отклик длины {response.Count}, а наблюдений {n}.", nameof(response));
        if (n == 0) throw new ArgumentException("Нет наблюдений.", nameof(design));
        if (!(alpha >= 0)) throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "Сила штрафа должна быть ≥ 0.");
        if (!(l1Ratio >= 0 && l1Ratio <= 1)) throw new ArgumentOutOfRangeException(nameof(l1Ratio), l1Ratio, "Доля L1 должна быть в [0; 1].");
        if (!(tolerance > 0)) throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "Допуск должен быть > 0.");

        // Центрирование: свободный член не штрафуется
        var mean = new double[p];
        var x = new double[p][];
        var colNorm2 = new double[p];
        for (int j = 0; j < p; j++)
        {
            x[j] = new double[n];
            for (int i = 0; i < n; i++) x[j][i] = design[i, j];

            mean[j] = x[j].Mean();
            for (int i = 0; i < n; i++) x[j][i] -= mean[j];

            colNorm2[j] = Dot(x[j], x[j]);
        }

        double yMean = response.Mean();

        var y = new double[n];
        for (int i = 0; i < n; i++) y[i] = response[i] - yMean;

        double l1Reg = alpha * l1Ratio * n, l2Reg = alpha * (1 - l1Ratio) * n;
        var w = new double[p];
        var r = (double[])y.Clone();
        double yNorm2 = Dot(y, y), tol = tolerance * yNorm2;
        int iteration = 0;
        bool converged = false;

        while (iteration < maxIterations)
        {
            iteration++;
            double maxStep = 0, maxW = 0;

            for (int j = 0; j < p; j++)
            {
                if (colNorm2[j] == 0) continue;

                double old = w[j];
                if (old != 0) Axpy(old, x[j], r);

                double tmp = Dot(x[j], r);
                w[j] = Math.Sign(tmp) * Math.Max(Math.Abs(tmp) - l1Reg, 0) / (colNorm2[j] + l2Reg);

                if (w[j] != 0) Axpy(-w[j], x[j], r);

                maxStep = Math.Max(maxStep, Math.Abs(w[j] - old));
                maxW = Math.Max(maxW, Math.Abs(w[j]));
            }

            // Как в sklearn: зазор двойственности считается, когда шаг мал относительно весов
            if (maxW == 0 || maxStep / maxW < tolerance || iteration == maxIterations)
            {
                if (DualityGap(x, y, w, r, l1Reg, l2Reg) < tol)
                {
                    converged = true;
                    break;
                }
            }
        }

        double intercept = yMean;
        for (int j = 0; j < p; j++) intercept -= mean[j] * w[j];

        return new ElasticNetFit(intercept, new Vector(w), iteration, converged);
    }

    /// <summary>
    /// Субградиент штрафа l1·‖w‖₁ + l2/2·‖w‖² по весам: l1·sign(w) + l2·w — для собственных спусков
    /// (оптимизаторы, онлайн-обновления). В нуле знак равен нулю (как <see cref="Math.Sign(double)"/>).
    /// </summary>
    /// <param name="weights">Веса.</param>
    /// <param name="l1">Коэффициент L1.</param>
    /// <param name="l2">Коэффициент L2.</param>
    public static Vector PenaltySubgradient(Vector weights, double l1, double l2)
    {
        ArgumentNullException.ThrowIfNull(weights);
        var g = new Vector(weights.Count);
        for (int i = 0; i < weights.Count; i++) g[i] = l1 * Math.Sign(weights[i]) + l2 * weights[i];
        return g;
    }

    /// <inheritdoc cref="PenaltySubgradient(Vector, double, double)"/>
    public static double PenaltySubgradient(double weight, double l1, double l2) => l1 * Math.Sign(weight) + l2 * weight;

    private static double DualityGap(double[][] x, double[] y, double[] w, double[] r, double l1Reg, double l2Reg)
    {
        int p = w.Length;
        double dualNorm = 0, wNorm2 = 0, l1Norm = 0;

        for (int j = 0; j < p; j++)
        {
            double xta = Dot(x[j], r) - l2Reg * w[j];
            dualNorm = Math.Max(dualNorm, Math.Abs(xta));
            wNorm2 += w[j] * w[j];
            l1Norm += Math.Abs(w[j]);
        }

        double rNorm2 = Dot(r, r), scale, gap;
        if (dualNorm > l1Reg)
        {
            scale = l1Reg / dualNorm;
            gap = 0.5 * (rNorm2 + rNorm2 * scale * scale);
        }
        else
        {
            scale = 1;
            gap = rNorm2;
        }

        return gap + l1Reg * l1Norm - scale * Dot(r, y) + 0.5 * l2Reg * (1 + scale * scale) * wNorm2;
    }

    private static double Dot(double[] a, double[] b) => Vector.Dot(a.AsSpan(), b.AsSpan());

    private static void Axpy(double a, double[] x, double[] y) => Convolver.Axpy(a, x, y);
}
