using AI.DataStructs;
using AI.DataStructs.Algebraic;
using AI.HighLevelFunctions;
using AI.ML.DataHandling.DataSets;
using AI.ML.Json;
using AI.Statistics;
using System;
using System.IO;
using System.Linq;

namespace AI.ML.Classification;

/// <summary>
/// Линейный дискриминантный анализ Фишера: гауссовы классы с общей ковариацией.
/// </summary>
/// <remarks>
/// <para>Как sklearn <c>LinearDiscriminantAnalysis(solver="lsqr")</c>: средние классов μ_k, доли классов π_k, общая
/// ковариация Σ = (1/n)·Σᵢ (xᵢ − μ_{yᵢ})(xᵢ − μ_{yᵢ})ᵀ (средневзвешенная по долям смещённая ковариация классов).
/// Решающая функция класса k: δ_k(x) = wₖ·x + b_k, где Σ·wₖ = μ_k (Холецкий ядра) и b_k = −½·μ_k·wₖ + ln π_k;
/// вероятности — мягкий максимум δ.</para>
/// <para>Классы — числа 0…K−1. Вырожденная Σ (признак-константа, признаков больше, чем объектов) — исключение
/// разложения Холецкого, а не тихий ответ.</para>
/// </remarks>
[Serializable]
public class LinearDiscriminant : IClassifier
{
    /// <summary>Коэффициенты wₖ решающих функций (строка на класс).</summary>
    public Vector[] Coefficients { get; set; } = [];

    /// <summary>Свободные члены b_k.</summary>
    public Vector Intercepts { get; set; } = new Vector(0);

    /// <summary>Средние классов μ_k.</summary>
    public Vector[] Means { get; set; } = [];

    /// <summary>Доли классов π_k.</summary>
    public Vector Priors { get; set; } = new Vector(0);

    /// <inheritdoc/>
    public void Train(Vector[] features, int[] classes)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(classes);
        if (features.Length != classes.Length || features.Length == 0)
            throw new ArgumentException("Объектов и меток должно быть поровну и больше нуля", nameof(classes));
        if (classes.Any(c => c < 0))
            throw new ArgumentException("Метки классов — числа от 0", nameof(classes));

        int n = features.Length, d = features[0].Count, k = classes.Max() + 1;
        var counts = new int[k];
        Means = new Vector[k];
        for (int c = 0; c < k; c++) Means[c] = new Vector(d);
        for (int i = 0; i < n; i++)
        {
            Means[classes[i]] += features[i];
            counts[classes[i]]++;
        }

        if (counts.Any(c => c == 0))
            throw new ArgumentException("У каждого класса 0…K−1 должен быть хотя бы один объект", nameof(classes));

        for (int c = 0; c < k; c++) Means[c] /= counts[c];

        var covariance = new Matrix(d, d);
        for (int i = 0; i < n; i++)
        {
            Vector r = features[i] - Means[classes[i]];
            for (int a = 0; a < d; a++)
                for (int b = 0; b < d; b++)
                    covariance[a, b] += r[a] * r[b] / n;
        }

        Matrix lower = CholeskyDecomposition.Decompose(covariance);
        Priors = new Vector(k);
        Intercepts = new Vector(k);
        Coefficients = new Vector[k];
        for (int c = 0; c < k; c++)
        {
            Priors[c] = (double)counts[c] / n;
            Coefficients[c] = CholeskyDecomposition.SolveFactored(lower, Means[c]);
            Intercepts[c] = (-0.5 * Vector.Dot(Means[c], Coefficients[c])) + Math.Log(Priors[c]);
        }
    }

    /// <inheritdoc/>
    public void Train(VectorDataset dataset)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        Train([.. dataset.Select(item => item.Features)], [.. dataset.Select(item => item.ClassMark)]);
    }

    /// <summary>Решающие функции δ_k(x) всех классов.</summary>
    /// <param name="inp">Объект.</param>
    public Vector Decision(Vector inp)
    {
        ArgumentNullException.ThrowIfNull(inp);
        var decision = new Vector(Coefficients.Length);
        for (int c = 0; c < Coefficients.Length; c++)
            decision[c] = Vector.Dot(Coefficients[c], inp) + Intercepts[c];
        return decision;
    }

    /// <inheritdoc/>
    public int Classify(Vector inp)
    {
        Vector decision = Decision(inp);
        int best = 0;
        for (int c = 1; c < decision.Count; c++)
            if (decision[c] > decision[best]) best = c;
        return best;
    }

    /// <inheritdoc/>
    public Vector ClassifyProbVector(Vector inp)
    {
        double[] decision = Decision(inp).ToArray();
        var probabilities = new double[decision.Length];
        StatUtils.Softmax(decision, probabilities);
        return new Vector(probabilities);
    }

    /// <inheritdoc/>
    public void Save(string path) => SafeSerializer.Save(path, this, AiMlJsonOptions.Default);

    /// <inheritdoc/>
    public void Save(Stream stream) => SafeSerializer.Save(stream, this, AiMlJsonOptions.Default);

    /// <summary>Загрузка из файла.</summary>
    /// <param name="path">Путь.</param>
    public static LinearDiscriminant Load(string path) => SafeSerializer.Load<LinearDiscriminant>(path, AiMlJsonOptions.Default);
}
