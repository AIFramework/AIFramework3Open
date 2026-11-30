using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;

namespace AI.Econometrics;

/// <summary>
/// Результат регрессии Кокса: коэффициенты, их ковариация (обратная информационная матрица), частичное
/// правдоподобие, базовый накопленный риск по Бреслоу и индекс конкордации Харрелла.
/// </summary>
/// <param name="Beta">Коэффициенты</param>
/// <param name="Covariance">Ковариация оценок; null, если информационная матрица перестала быть положительно определённой</param>
/// <param name="LogPartialLikelihood">Логарифм частичного правдоподобия в оптимуме</param>
/// <param name="Iterations">Число итераций Ньютона</param>
/// <param name="BaselineTimes">Моменты событий</param>
/// <param name="BaselineCumulativeHazard">Базовый накопленный риск H₀(t) по Бреслоу</param>
/// <param name="ConcordanceIndex">Индекс конкордации Харрелла</param>
public sealed record CoxFit(
    double[] Beta, Matrix? Covariance, double LogPartialLikelihood, int Iterations,
    double[] BaselineTimes, double[] BaselineCumulativeHazard, double ConcordanceIndex)
{
    /// <summary>Стандартная ошибка коэффициента j; NaN, если ковариация недоступна.</summary>
    /// <param name="j">Номер коэффициента</param>
    public double StandardError(int j) => Covariance is null ? double.NaN : Math.Sqrt(Math.Max(Covariance[j, j], 0));

    /// <summary>Линейный предиктор β′x — логарифм относительного риска.</summary>
    /// <param name="covariates">Ковариаты</param>
    public double RiskScore(IReadOnlyList<double> covariates)
    {
        ArgumentNullException.ThrowIfNull(covariates);
        double s = 0;
        for (int j = 0; j < Math.Min(Beta.Length, covariates.Count); j++) s += Beta[j] * covariates[j];
        return s;
    }

    /// <summary>Индивидуальная кривая доживания S(t | x) = exp(−H₀(t)·exp(β′x)) в моменты <see cref="BaselineTimes"/>.</summary>
    /// <param name="covariates">Ковариаты</param>
    public double[] PredictSurvival(IReadOnlyList<double> covariates)
    {
        double hr = Math.Exp(RiskScore(covariates));
        return [.. BaselineCumulativeHazard.Select(h => Math.Exp(-h * hr))];
    }
}

/// <summary>
/// Регрессия пропорциональных рисков Кокса (частичное правдоподобие, совпадения по Бреслоу, метод Ньютона с
/// ограничением шага) — единственная реализация во фреймворке (сверена со statsmodels <c>PHReg(ties="breslow")</c>).
/// </summary>
/// <remarks>Толкования для предметных областей — в их сборках (AI.Economics <c>CoxProportionalHazards</c>).</remarks>
public static class CoxRegression
{
    /// <summary>Максимальное изменение коэффициента за одну итерацию Ньютона.</summary>
    private const double MaxNewtonStep = 2.0;

    /// <summary>Обучает модель методом Ньютона — Рафсона по частичному правдоподобию.</summary>
    /// <param name="covariates">Ковариаты: строка — объект, столбец — признак</param>
    /// <param name="time">Время наблюдения</param>
    /// <param name="observed">Событие произошло</param>
    /// <param name="maxIterations">Максимум итераций Ньютона</param>
    /// <param name="tolerance">Порог сходимости по приросту правдоподобия</param>
    /// <exception cref="ArgumentException">Нет наблюдений или ковариат, длины различаются.</exception>
    /// <exception cref="InvalidOperationException">
    /// Информационная матрица в начальной точке не положительно определена: ковариаты постоянны,
    /// линейно зависимы или событий нет.
    /// </exception>
    public static CoxFit Fit(double[,] covariates, IReadOnlyList<double> time, IReadOnlyList<bool> observed,
        int maxIterations = 50, double tolerance = 1e-9)
    {
        ArgumentNullException.ThrowIfNull(covariates);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(observed);

        int n = covariates.GetLength(0), p = covariates.GetLength(1);

        if (n == 0 || p == 0) throw new ArgumentException("Нужны наблюдения с ковариатами.", nameof(covariates));

        if (time.Count != n || observed.Count != n) throw new ArgumentException("Длины ковариат, времени и событий различаются.", nameof(time));

        // По возрастанию времени (устойчиво): множество риска — хвост массива
        int[] order = [.. Enumerable.Range(0, n).OrderBy(i => time[i])];
        var x = new double[n, p];
        var t = new double[n];
        var evt = new bool[n];

        for (int r = 0; r < n; r++)
        {
            for (int j = 0; j < p; j++) x[r, j] = covariates[order[r], j];
            t[r] = time[order[r]];
            evt[r] = observed[order[r]];
        }

        return Newton(x, t, evt, p, maxIterations, tolerance);
    }

    private static CoxFit Newton(double[,] x, double[] time, bool[] evt, int p, int maxIterations, double tolerance)
    {
        var beta = new double[p];
        double previous = double.NegativeInfinity;
        Matrix? lastFactor = null;
        bool informationLost = false;
        int iterations = 0;

        for (int iter = 1; iter <= maxIterations; iter++)
        {
            (double ll, Vector gradient, Matrix information) = Derivatives(x, time, evt, beta);

            if (!CholeskyDecomposition.TryDecompose(information, out Matrix factor))
            {
                if (iter == 1)
                    throw new InvalidOperationException(
                        "Информационная матрица частичного правдоподобия не является положительно определённой " +
                        "в начальной точке: ковариаты постоянны, линейно зависимы или событий нет.");

                // Оценки остаются с предыдущего шага, но стандартные ошибки по матрице из другой точки не подставляются
                informationLost = true;
                lastFactor = null;
                break;
            }

            lastFactor = factor;
            Vector step = CholeskyDecomposition.SolveFactored(factor, gradient);

            // Демпфирование шага. Без него на разделимых данных (когда ковариата
            // безошибочно предсказывает, кто уйдёт раньше) частичное
            // правдоподобие монотонно, оценка уходит в бесконечность и
            // стандартные ошибки теряют смысл. Ограничение шага оставляет
            // коэффициент большим, но конечным, и сохраняет знак эффекта
            for (int j = 0; j < p; j++)
                beta[j] += Math.Clamp(step[j], -MaxNewtonStep, MaxNewtonStep);

            iterations = iter;
            if (Math.Abs(ll - previous) < tolerance) { previous = ll; break; }
            previous = ll;
        }

        (double logLikelihood, _, _) = Derivatives(x, time, evt, beta);
        Matrix? covariance = informationLost || lastFactor is null ? null : CholeskyDecomposition.InverseFromFactor(lastFactor);
        (double[] baselineTimes, double[] hazard) = Baseline(x, time, evt, beta);

        return new CoxFit(beta, covariance, logLikelihood, iterations, baselineTimes, hazard, Concordance(x, time, evt, beta));
    }

    /// <summary>
    /// Логарифм частичного правдоподобия, его градиент и информационная матрица
    /// (взятая со знаком плюс, то есть минус гессиан).
    /// </summary>
    private static (double LogLikelihood, Vector Gradient, Matrix Information) Derivatives(
        double[,] x, double[] time, bool[] evt, double[] beta)
    {
        int n = time.Length;
        int p = beta.Length;

        double ll = 0;
        var gradient = new Vector(p);
        var information = new Matrix(p, p);

        var eta = new double[n];
        for (int i = 0; i < n; i++)
        {
            double s = 0;
            for (int j = 0; j < p; j++) s += beta[j] * x[i, j];
            eta[i] = s;
        }

        int index = 0;
        while (index < n)
        {
            double t = time[index];
            int tieEnd = index;
            while (tieEnd < n && Math.Abs(time[tieEnd] - t) < 1e-12) tieEnd++;

            var deaths = new List<int>();
            for (int i = index; i < tieEnd; i++)
                if (evt[i]) deaths.Add(i);

            if (deaths.Count > 0)
            {
                // Множество риска: все, чьё время наблюдения не меньше текущего
                double sum0 = 0;
                var sum1 = new double[p];
                var sum2 = new double[p, p];

                for (int i = index; i < n; i++)
                {
                    double w = Math.Exp(eta[i]);
                    sum0 += w;
                    for (int j = 0; j < p; j++)
                    {
                        sum1[j] += w * x[i, j];
                        for (int k = 0; k < p; k++) sum2[j, k] += w * x[i, j] * x[i, k];
                    }
                }

                if (sum0 <= 0) { index = tieEnd; continue; }

                int d = deaths.Count;
                foreach (int i in deaths)
                {
                    ll += eta[i];
                    for (int j = 0; j < p; j++) gradient[j] += x[i, j];
                }

                ll -= d * Math.Log(sum0);

                for (int j = 0; j < p; j++)
                {
                    double mj = sum1[j] / sum0;
                    gradient[j] -= d * mj;

                    for (int k = 0; k < p; k++)
                        information[j, k] += d * ((sum2[j, k] / sum0) - (mj * (sum1[k] / sum0)));
                }
            }

            index = tieEnd;
        }

        return (ll, gradient, information);
    }

    /// <summary>Базовый накопленный риск по оценке Бреслоу.</summary>
    private static (double[] Times, double[] Hazard) Baseline(double[,] x, double[] time, bool[] evt, double[] beta)
    {
        int n = time.Length;
        int p = beta.Length;

        var eta = new double[n];
        for (int i = 0; i < n; i++)
        {
            double s = 0;
            for (int j = 0; j < p; j++) s += beta[j] * x[i, j];
            eta[i] = Math.Exp(s);
        }

        var times = new List<double>();
        var hazard = new List<double>();
        double cumulative = 0;

        int index = 0;
        while (index < n)
        {
            double t = time[index];
            int tieEnd = index;
            int deaths = 0;
            while (tieEnd < n && Math.Abs(time[tieEnd] - t) < 1e-12)
            {
                if (evt[tieEnd]) deaths++;
                tieEnd++;
            }

            if (deaths > 0)
            {
                double riskSum = 0;
                for (int i = index; i < n; i++) riskSum += eta[i];
                if (riskSum > 0)
                {
                    cumulative += deaths / riskSum;
                    times.Add(t);
                    hazard.Add(cumulative);
                }
            }

            index = tieEnd;
        }

        return ([.. times], [.. hazard]);
    }

    /// <summary>
    /// Индекс конкордации: доля сравнимых пар, в которых клиент с большим
    /// риском ушёл раньше. 0,5 — предсказание не лучше монетки.
    /// </summary>
    private static double Concordance(double[,] x, double[] time, bool[] evt, double[] beta)
    {
        int n = time.Length;
        int p = beta.Length;

        var risk = new double[n];
        for (int i = 0; i < n; i++)
        {
            double s = 0;
            for (int j = 0; j < p; j++) s += beta[j] * x[i, j];
            risk[i] = s;
        }

        double concordant = 0, comparable = 0;

        for (int i = 0; i < n; i++)
        {
            if (!evt[i]) continue;
            for (int j = 0; j < n; j++)
            {
                if (i == j || time[j] <= time[i]) continue;

                comparable++;
                if (risk[i] > risk[j]) concordant++;
                else if (Math.Abs(risk[i] - risk[j]) < 1e-12) concordant += 0.5;
            }
        }

        return comparable > 0 ? concordant / comparable : double.NaN;
    }
}
