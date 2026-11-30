#nullable enable
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using System;
using System.Collections.Generic;

namespace AI.Statistics;

/// <summary>Результат оценивания логит-модели.</summary>
public sealed class LogitFit
{
    /// <summary>Оценки коэффициентов в порядке столбцов матрицы плана.</summary>
    public Vector Coefficients { get; init; } = new(0);

    /// <summary>Таблица коэффициентов: z и p по нормальному закону (модель правдоподобия, как statsmodels).</summary>
    public IReadOnlyList<CoefficientEstimate> Table { get; init; } = [];

    /// <summary>Ковариация оценок — обратная информационная матрица; NaN, если гессиан необратим.</summary>
    public Matrix Covariance { get; init; } = new(0, 0);

    /// <summary>Расчётные вероятности.</summary>
    public Vector Probabilities { get; init; } = new(0);

    /// <summary>Логарифм правдоподобия.</summary>
    public double LogLikelihood { get; init; }

    /// <summary>Логарифм правдоподобия модели с одной константой.</summary>
    public double NullLogLikelihood { get; init; }

    /// <summary>Псевдо-R² Макфаддена 1 − ℓ/ℓ₀.</summary>
    public double McFaddenRSquared { get; init; }

    /// <summary>Критерий Акаике.</summary>
    public double Aic { get; init; }

    /// <summary>Байесовский критерий.</summary>
    public double Bic { get; init; }

    /// <summary>Сошёлся ли метод Ньютона.</summary>
    public bool Converged { get; init; }

    /// <summary>Число итераций.</summary>
    public int Iterations { get; init; }

    /// <summary>Предупреждения: необратимый гессиан (полное разделение классов), отсутствие сходимости.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>
/// Бинарная логистическая регрессия методом Ньютона.
/// </summary>
/// <remarks>
/// Единственная реализация логита во фреймворке (прежние: логит в <c>LimitedDependent</c> и внутренний
/// <c>Numerics.LogisticRegression</c> эконометрики). Шаг Ньютона решается разложением Холецкого информационной
/// матрицы XᵀWX и уполовинивается, пока правдоподобие не вырастет (покоординатное ограничение шага ломало направление
/// и на почти коллинеарных признаках не сходилось). Ошибки — по обратной информационной матрице, p-значения и интервалы —
/// по нормальному закону, как <c>statsmodels.Logit</c>. Необратимый гессиан не подменяется: коэффициенты остаются,
/// ошибки — NaN, причина — в <see cref="LogitFit.Warnings"/>.
/// </remarks>
public static class BinaryLogit
{
    /// <summary>
    /// Оценивает логит по матрице плана (свободный член — столбец единиц, если нужен).
    /// </summary>
    /// <param name="design">Матрица плана n×k.</param>
    /// <param name="response">Отклик из нулей и единиц.</param>
    /// <param name="ridge">
    /// Гребневой штраф ½·λ·Σβⱼ² на все коэффициенты, кроме свободного члена; 0 — обычный логит. Нужен, когда признаков много
    /// или они почти зависимы по построению; ошибки тогда — по штрафованной информационной матрице.
    /// </param>
    /// <param name="maxIterations">Наибольшее число итераций.</param>
    /// <param name="tolerance">Порог сходимости по сумме модулей шага.</param>
    /// <exception cref="ArgumentException">Отклик не бинарный или размерности не согласованы.</exception>
    public static LogitFit Fit(Matrix design, Vector response, double ridge = 0, int maxIterations = 100, double tolerance = 1e-10)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentOutOfRangeException.ThrowIfNegative(ridge);

        int n = design.Height, k = design.Width;
        if (response.Count != n)
            throw new ArgumentException($"Строк матрицы плана {n}, а длина отклика {response.Count}.", nameof(response));
        if (n <= k)
            throw new ArgumentException("Наблюдений должно быть больше числа параметров.", nameof(design));

        double share = 0;
        foreach (double value in response)
        {
            if (value is not (0 or 1))
                throw new ArgumentException("Бинарный отклик должен состоять из нулей и единиц.", nameof(response));
            share += value;
        }

        share /= n;

        var beta = new Vector(k);
        int intercept = -1;
        for (int j = 0; j < k && intercept < 0; j++)
        {
            bool ones = true;
            for (int i = 0; i < n && ones; i++) ones = design.Data[(i * k) + j] == 1;
            if (ones) intercept = j;
        }

        double clamped = Math.Clamp(share, 1e-6, 1 - 1e-6);
        if (intercept >= 0) beta[intercept] = Math.Log(clamped / (1 - clamped));

        double Objective(Vector b)
        {
            Vector index = design.MulMatrOnVectColumn(b);
            double total = 0;
            for (int i = 0; i < n; i++) total += response[i] == 1 ? LogLogistic(index[i]) : LogLogistic(-index[i]);
            for (int j = 0; j < k; j++) if (j != intercept) total -= 0.5 * ridge * b[j] * b[j];
            return total;
        }

        bool converged = false;
        int iterations = 0;
        Matrix? factor = null;
        var probabilities = new Vector(n);
        var weights = new Vector(n);
        double current = Objective(beta);

        for (int iteration = 1; iteration <= maxIterations; iteration++)
        {
            iterations = iteration;
            Vector index = design.MulMatrOnVectColumn(beta);
            var score = new Vector(n);

            for (int i = 0; i < n; i++)
            {
                double p = Logistic(index[i]);
                probabilities[i] = p;
                weights[i] = p * (1 - p);
                score[i] = response[i] - p;
            }

            Matrix information = design.Gram(weights);
            Vector gradient = design.TransposeMultiply(score);
            for (int j = 0; j < k; j++)
            {
                if (j == intercept) continue;
                information[j, j] += ridge;
                gradient[j] -= ridge * beta[j];
            }

            if (!CholeskyDecomposition.TryDecompose(information, out Matrix lower))
            {
                factor = null;
                break;
            }

            factor = lower;
            Vector step = CholeskyDecomposition.SolveFactored(lower, gradient);

            // Уполовинивание шага, пока штрафованное правдоподобие не перестанет падать
            double t = 1, next;
            Vector candidate;
            do
            {
                candidate = new Vector(k);
                for (int j = 0; j < k; j++) candidate[j] = beta[j] + (t * step[j]);
                next = Objective(candidate);
                t /= 2;
            }
            while (next < current - (1e-12 * Math.Abs(current)) && t > 1e-10);

            double magnitude = 0;
            for (int j = 0; j < k; j++) magnitude += Math.Abs(candidate[j] - beta[j]);

            beta = candidate;
            current = next;

            if (magnitude < tolerance) { converged = true; break; }
        }


        // Вероятности и правдоподобие в итоговой точке
        Vector finalIndex = design.MulMatrOnVectColumn(beta);
        double logLikelihood = 0;
        for (int i = 0; i < n; i++)
        {
            double p = Logistic(finalIndex[i]);
            probabilities[i] = p;
            logLikelihood += response[i] == 1 ? LogLogistic(finalIndex[i]) : LogLogistic(-finalIndex[i]);
        }

        var warnings = new List<string>();
        Matrix covariance;
        if (factor is null)
        {
            covariance = new Matrix(k, k);
            for (int i = 0; i < covariance.Data.Length; i++) covariance.Data[i] = double.NaN;
            warnings.Add("Гессиан необратим, ошибки не определены: информационная матрица не положительно определена " +
                "(полное разделение классов или линейно зависимые регрессоры).");
        }
        else
        {
            covariance = CholeskyDecomposition.InverseFromFactor(factor);
        }

        if (!converged && factor is not null)
            warnings.Add($"Метод Ньютона не сошёлся за {maxIterations} итераций.");

        var errors = new double[k];
        for (int j = 0; j < k; j++) errors[j] = Math.Sqrt(covariance[j, j]);

        // Модель с одной константой: логарифм правдоподобия −n·H(доля), H — энтропия канона
        double nullLogLikelihood = -n * Statistic.Entropy([share, 1 - share]);

        return new LogitFit
        {
            Coefficients = beta,
            Table = CoefficientEstimate.Table(beta.ToArray(), errors, double.PositiveInfinity),
            Covariance = covariance,
            Probabilities = probabilities,
            LogLikelihood = logLikelihood,
            NullLogLikelihood = nullLogLikelihood,
            McFaddenRSquared = nullLogLikelihood != 0 ? 1 - (logLikelihood / nullLogLikelihood) : double.NaN,
            Aic = (-2 * logLikelihood) + (2 * k),
            Bic = (-2 * logLikelihood) + (k * Math.Log(n)),
            Converged = converged,
            Iterations = iterations,
            Warnings = warnings,
        };
    }

    /// <summary>Логистическая функция 1/(1 + e⁻ˣ) без переполнения.</summary>
    public static double Logistic(double x) => StatUtils.Logistic(x);

    /// <summary>
    /// Вероятность единицы для объекта по коэффициентам модели со свободным членом первым: σ(β₀ + Σ βⱼ·xⱼ).
    /// </summary>
    /// <param name="coefficients">[β₀, β₁, …, β_d] — свободный член и веса признаков.</param>
    /// <param name="features">Признаки объекта (d штук).</param>
    /// <exception cref="ArgumentException">Длины не согласованы.</exception>
    public static double Probability(Vector coefficients, Vector features)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        ArgumentNullException.ThrowIfNull(features);
        if (coefficients.Count != features.Count + 1)
            throw new ArgumentException($"Коэффициентов {coefficients.Count}, признаков {features.Count}: нужно на один больше", nameof(features));

        ReadOnlySpan<double> weights = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(coefficients)[1..];
        return StatUtils.Logistic(coefficients[0] + Vector.Dot(weights, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(features)));
    }

    // ln σ(x) = −ln(1 + e⁻ˣ), устойчиво на хвостах
    private static double LogLogistic(double x) => x >= 0 ? -Math.Log(1 + Math.Exp(-x)) : x - Math.Log(1 + Math.Exp(x));
}
