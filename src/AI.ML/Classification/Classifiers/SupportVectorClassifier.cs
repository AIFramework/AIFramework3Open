using AI.DataStructs;
using AI.DataStructs.Algebraic;
using AI.ML.DataHandling.DataSets;
using AI.ML.Json;
using AI.Statistics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AI.ML.Classification;

/// <summary>Ядро машины опорных векторов.</summary>
public enum SvmKernel
{
    /// <summary>K(x, z) = x·z.</summary>
    Linear,

    /// <summary>K(x, z) = exp(−γ·|x − z|²).</summary>
    Rbf,

    /// <summary>K(x, z) = (γ·x·z + coef0)^degree.</summary>
    Polynomial,
}

/// <summary>
/// Машина опорных векторов (C-SVC): двойственная задача, решаемая SMO, как sklearn <c>svm.SVC</c> / LIBSVM.
/// </summary>
/// <remarks>
/// <para>Двойственная задача: min ½·αᵀQα − Σα при 0 ≤ αᵢ ≤ C и Σ yᵢαᵢ = 0, Q_ij = yᵢyⱼK(xᵢ, xⱼ). SMO меняет за шаг
/// пару переменных; пара выбирается по второму порядку (Фан, Чен, Лин, 2005 — правило WSS3 LIBSVM), остановка — когда
/// нарушение условий ККТ m(α) − M(α) не больше <see cref="Tolerance"/> (1e-3, как в sklearn). Свободный член — среднее
/// по свободным опорным векторам. Решающая функция f(x) = Σ αᵢyᵢK(xᵢ, x) + b.</para>
/// <para>Матрица ядра считается целиком (n² чисел): метод рассчитан на выборки до нескольких тысяч объектов.</para>
/// <para>Больше двух классов — «один против одного» (K(K−1)/2 машин) и голосование, ничья — меньший номер класса,
/// как в LIBSVM. <see cref="ClassifyProbVector"/> — не калиброванные вероятности Платта: для двух классов
/// логистическая функция f(x), для многих — доли голосов.</para>
/// </remarks>
[Serializable]
public class SupportVectorClassifier : IClassifier
{
    /// <summary>Ядро.</summary>
    public SvmKernel Kernel { get; set; } = SvmKernel.Rbf;

    /// <summary>Штраф за нарушение зазора C &gt; 0.</summary>
    public double C { get; set; } = 1.0;

    /// <summary>γ ядер RBF и полиномиального; не больше 0 — «scale» sklearn: 1/(число признаков·дисперсия X).</summary>
    public double Gamma { get; set; }

    /// <summary>Степень полиномиального ядра.</summary>
    public int Degree { get; set; } = 3;

    /// <summary>Свободный член полиномиального ядра.</summary>
    public double Coef0 { get; set; }

    /// <summary>Допуск остановки SMO по нарушению условий ККТ.</summary>
    public double Tolerance { get; set; } = 1e-3;

    /// <summary>Предел итераций SMO.</summary>
    public int MaxIterations { get; set; } = 1_000_000;

    /// <summary>Опорные векторы всех машин.</summary>
    public Vector[] SupportVectors { get; set; } = [];

    /// <summary>Двоичные машины «класс a против класса b» (a &lt; b).</summary>
    public List<BinaryMachine> Machines { get; set; } = [];

    /// <summary>Число классов.</summary>
    public int Classes { get; set; }

    /// <summary>γ, использованная при обучении.</summary>
    public double FittedGamma { get; set; }

    /// <summary>Одна двоичная машина: коэффициенты αᵢyᵢ при опорных векторах и свободный член.</summary>
    [Serializable]
    public sealed class BinaryMachine
    {
        /// <summary>Класс с меткой +1.</summary>
        public int Positive { get; set; }

        /// <summary>Класс с меткой −1.</summary>
        public int Negative { get; set; }

        /// <summary>Номера опорных векторов в <see cref="SupportVectors"/>.</summary>
        public int[] Support { get; set; } = [];

        /// <summary>αᵢyᵢ.</summary>
        public double[] DualCoefficients { get; set; } = [];

        /// <summary>Свободный член b.</summary>
        public double Intercept { get; set; }

        /// <summary>Итераций SMO.</summary>
        public int Iterations { get; set; }
    }

    /// <inheritdoc/>
    public void Train(Vector[] features, int[] classes)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(classes);
        if (features.Length != classes.Length || features.Length < 2)
            throw new ArgumentException("Объектов и меток должно быть поровну, не меньше двух", nameof(classes));
        if (!(C > 0))
            throw new ArgumentOutOfRangeException(nameof(C), "C должно быть положительным");

        Classes = classes.Max() + 1;
        FittedGamma = Gamma > 0 ? Gamma : ScaleGamma(features);

        var support = new Dictionary<int, int>();
        var supportVectors = new List<Vector>();
        Machines = [];
        for (int a = 0; a < Classes; a++)
        {
            for (int b = a + 1; b < Classes; b++)
            {
                int[] members = [.. Enumerable.Range(0, features.Length).Where(i => classes[i] == a || classes[i] == b)];
                if (members.Length == 0)
                    continue;

                double[] y = [.. members.Select(i => classes[i] == a ? 1.0 : -1.0)];
                var (alpha, intercept, iterations) = Solve([.. members.Select(i => features[i])], y);

                var machine = new BinaryMachine { Positive = a, Negative = b, Intercept = intercept, Iterations = iterations };
                var sv = new List<int>();
                var coefficients = new List<double>();
                for (int m = 0; m < members.Length; m++)
                {
                    if (alpha[m] <= 0)
                        continue;
                    if (!support.TryGetValue(members[m], out int index))
                    {
                        index = supportVectors.Count;
                        support[members[m]] = index;
                        supportVectors.Add(features[members[m]]);
                    }

                    sv.Add(index);
                    coefficients.Add(alpha[m] * y[m]);
                }

                machine.Support = [.. sv];
                machine.DualCoefficients = [.. coefficients];
                Machines.Add(machine);
            }
        }

        SupportVectors = [.. supportVectors];
    }

    /// <inheritdoc/>
    public void Train(VectorDataset dataset)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        Train([.. dataset.Select(item => item.Features)], [.. dataset.Select(item => item.ClassMark)]);
    }

    /// <summary>Решающие функции машин «a против b» в порядке <see cref="Machines"/> (f &gt; 0 — класс a).</summary>
    /// <param name="inp">Объект.</param>
    public double[] Decision(Vector inp)
    {
        ArgumentNullException.ThrowIfNull(inp);
        var kernel = new double[SupportVectors.Length];
        for (int i = 0; i < kernel.Length; i++)
            kernel[i] = Evaluate(SupportVectors[i], inp);

        var decision = new double[Machines.Count];
        for (int m = 0; m < Machines.Count; m++)
        {
            BinaryMachine machine = Machines[m];
            double f = machine.Intercept;
            for (int s = 0; s < machine.Support.Length; s++)
                f += machine.DualCoefficients[s] * kernel[machine.Support[s]];
            decision[m] = f;
        }

        return decision;
    }

    /// <inheritdoc/>
    public int Classify(Vector inp)
    {
        int[] votes = Votes(Decision(inp));
        int best = 0;
        for (int c = 1; c < votes.Length; c++)
            if (votes[c] > votes[best]) best = c;
        return best;
    }

    /// <inheritdoc/>
    public Vector ClassifyProbVector(Vector inp)
    {
        double[] decision = Decision(inp);
        var result = new Vector(Classes);
        if (Machines.Count == 1 && Classes == 2)
        {
            result[0] = StatUtils.Logistic(decision[0]);
            result[1] = 1 - result[0];
            return result;
        }

        int[] votes = Votes(decision);
        for (int c = 0; c < Classes; c++)
            result[c] = (double)votes[c] / Machines.Count;
        return result;
    }

    /// <inheritdoc/>
    public void Save(string path) => SafeSerializer.Save(path, this, AiMlJsonOptions.Default);

    /// <inheritdoc/>
    public void Save(Stream stream) => SafeSerializer.Save(stream, this, AiMlJsonOptions.Default);

    /// <summary>Загрузка из файла.</summary>
    /// <param name="path">Путь.</param>
    public static SupportVectorClassifier Load(string path) => SafeSerializer.Load<SupportVectorClassifier>(path, AiMlJsonOptions.Default);

    private int[] Votes(double[] decision)
    {
        var votes = new int[Classes];
        for (int m = 0; m < Machines.Count; m++)
            votes[decision[m] > 0 ? Machines[m].Positive : Machines[m].Negative]++;
        return votes;
    }

    private double Evaluate(Vector x, Vector z) => Kernel switch
    {
        SvmKernel.Linear => Vector.Dot(x, z),
        SvmKernel.Rbf => Math.Exp(-FittedGamma * AI.Distances.BaseDist.SquaredEuclidean(x, z)),
        SvmKernel.Polynomial => Math.Pow((FittedGamma * Vector.Dot(x, z)) + Coef0, Degree),
        _ => throw new InvalidOperationException($"Неизвестное ядро {Kernel}"),
    };

    /// <summary>γ = 1/(d·Var(X)) по всем элементам X — gamma="scale" sklearn</summary>
    private static double ScaleGamma(Vector[] features)
    {
        double[] all = [.. features.SelectMany(v => v)];
        double variance = Statistic.CalcVariance(new Vector(all)) * (all.Length - 1) / all.Length;
        return variance > 0 ? 1.0 / (features[0].Count * variance) : 1.0;
    }

    /// <summary>SMO с выбором пары по второму порядку (WSS3 LIBSVM)</summary>
    private (double[] Alpha, double Intercept, int Iterations) Solve(Vector[] x, double[] y)
    {
        int n = x.Length;
        var q = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = i; j < n; j++)
            {
                double k = y[i] * y[j] * Evaluate(x[i], x[j]);
                q[i, j] = k;
                q[j, i] = k;
            }
        }

        var alpha = new double[n];
        var gradient = new double[n];
        Array.Fill(gradient, -1.0);
        const double Tau = 1e-12;
        int iteration = 0;

        for (; iteration < MaxIterations; iteration++)
        {
            // i: максимум −yᵢ∇ᵢ среди «можно увеличить yα»
            int i = -1;
            double gMax = double.NegativeInfinity;
            for (int t = 0; t < n; t++)
            {
                bool up = y[t] > 0 ? alpha[t] < C : alpha[t] > 0;
                if (up && -y[t] * gradient[t] >= gMax)
                {
                    gMax = -y[t] * gradient[t];
                    i = t;
                }
            }

            // j: второй порядок среди «можно уменьшить», M(α) — минимум −yⱼ∇ⱼ
            int j = -1;
            double gMin = double.PositiveInfinity, best = double.PositiveInfinity;
            for (int t = 0; t < n; t++)
            {
                bool low = y[t] > 0 ? alpha[t] > 0 : alpha[t] < C;
                if (!low)
                    continue;

                double value = -y[t] * gradient[t];
                if (value < gMin)
                    gMin = value;

                double b = gMax - value;
                if (i >= 0 && b > 0)
                {
                    double a = q[i, i] + q[t, t] - (2 * y[i] * y[t] * q[i, t]);
                    double score = -(b * b) / (a > 0 ? a : Tau);
                    if (score <= best)
                    {
                        best = score;
                        j = t;
                    }
                }
            }

            if (i < 0 || j < 0 || gMax - gMin <= Tolerance)
                break;

            // Шаг по паре (i, j) с обрезкой к ящику [0, C]
            double oldAi = alpha[i], oldAj = alpha[j];
            double quad = q[i, i] + q[j, j] - (2 * y[i] * y[j] * q[i, j]);
            if (quad <= 0) quad = Tau;

            if (y[i] != y[j])
            {
                double delta = (-gradient[i] - gradient[j]) / quad;
                double diff = alpha[i] - alpha[j];
                alpha[i] += delta;
                alpha[j] += delta;
                if (diff > 0 && alpha[j] < 0) { alpha[j] = 0; alpha[i] = diff; }
                else if (diff <= 0 && alpha[i] < 0) { alpha[i] = 0; alpha[j] = -diff; }
                if (diff > 0 && alpha[i] > C) { alpha[i] = C; alpha[j] = C - diff; }
                else if (diff <= 0 && alpha[j] > C) { alpha[j] = C; alpha[i] = C + diff; }
            }
            else
            {
                double delta = (gradient[i] - gradient[j]) / quad;
                double sum = alpha[i] + alpha[j];
                alpha[i] -= delta;
                alpha[j] += delta;
                if (sum > C && alpha[i] > C) { alpha[i] = C; alpha[j] = sum - C; }
                else if (sum <= C && alpha[j] < 0) { alpha[j] = 0; alpha[i] = sum; }
                if (sum > C && alpha[j] > C) { alpha[j] = C; alpha[i] = sum - C; }
                else if (sum <= C && alpha[i] < 0) { alpha[i] = 0; alpha[j] = sum; }
            }

            double dAi = alpha[i] - oldAi, dAj = alpha[j] - oldAj;
            for (int t = 0; t < n; t++)
                gradient[t] += (q[t, i] * dAi) + (q[t, j] * dAj);
        }

        // Свободный член: −ρ, ρ — среднее yᵢ∇ᵢ по свободным αᵢ (иначе середина допустимого отрезка), как LIBSVM
        double upper = double.PositiveInfinity, lower = double.NegativeInfinity, sumFree = 0;
        int free = 0;
        for (int t = 0; t < n; t++)
        {
            double yg = y[t] * gradient[t];
            if (alpha[t] > 0 && alpha[t] < C)
            {
                sumFree += yg;
                free++;
            }
            else if ((alpha[t] >= C && y[t] < 0) || (alpha[t] <= 0 && y[t] > 0))
            {
                upper = Math.Min(upper, yg);
            }
            else
            {
                lower = Math.Max(lower, yg);
            }
        }

        double rho = free > 0 ? sumFree / free : (upper + lower) / 2;
        return (alpha, -rho, iteration);
    }
}
