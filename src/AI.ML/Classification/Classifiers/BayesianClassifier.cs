using AI.DataStructs;
using AI.DataStructs.Algebraic;
using AI.ML.DataHandling.DataSets;
using AI.ML.Json;
using AI.Statistics.Distributions;
using AI.Statistics.MixtureModeling;
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace AI.ML.Classification;

/// <summary>
/// Гауссов наивный байесовский классификатор — как sklearn <c>GaussianNB</c>.
/// </summary>
/// <remarks>
/// <para>Класс k — нормальное распределение с независимыми признаками: среднее и смещённая дисперсия класса (делитель
/// n_k, канон ядра Statistic.CalcVariance) плюс сглаживание 1e-9·(наибольшая дисперсия признака по всей выборке), как <c>var_smoothing</c> sklearn. Априорные
/// вероятности — доли классов.</para>
/// <para>Апостериор считает канон ядра <see cref="Bayesian"/> в лог-шкале: ln π_k + ln p(x | k) и мягкий максимум.
/// Прежде плотности перемножались напрямую, и при многих признаках все уходили ниже 1e-300 — классификатор возвращал
/// равномерное распределение.</para>
/// </remarks>
[Serializable]
public class BayesianClassifier : IClassifier
{
    /// <summary>Средние классов.</summary>
    public Vector[] Means { get; set; } = [];

    /// <summary>СКО признаков в классах (со сглаживанием).</summary>
    public Vector[] Stds { get; set; } = [];

    /// <summary>Априорные вероятности классов.</summary>
    public Vector Priors { get; set; } = new Vector(0);

    [NonSerialized]
    private Bayesian _posterior;

    /// <summary>
    /// Необученный классификатор с заданными размерами: средние 0, СКО 1, равные априорные вероятности.
    /// </summary>
    /// <param name="nInp">Число признаков.</param>
    /// <param name="nOutp">Число классов.</param>
    public BayesianClassifier(int nInp, int nOutp)
    {
        Means = [.. Enumerable.Range(0, nOutp).Select(_ => new Vector(nInp))];
        Stds = [.. Enumerable.Range(0, nOutp).Select(_ => new Vector(nInp) + 1)];
        Priors = new Vector(nOutp) + (1.0 / nOutp);
    }

    /// <summary>Создать.</summary>
    public BayesianClassifier()
    {
    }

    /// <inheritdoc/>
    public int Classify(Vector inp) => Posterior.LogArgmaxND(inp);

    /// <inheritdoc/>
    public Vector ClassifyProbVector(Vector inp) => Posterior.Posterior(inp);

    /// <inheritdoc/>
    public void Save(string path) => SafeSerializer.Save(path, this, AiMlJsonOptions.Default);

    /// <inheritdoc/>
    public void Save(Stream stream) => SafeSerializer.Save(stream, this, AiMlJsonOptions.Default);

    /// <summary>Загрузка из файла.</summary>
    /// <param name="path">Путь.</param>
    public static BayesianClassifier Load(string path) => SafeSerializer.Load<BayesianClassifier>(path, AiMlJsonOptions.Default);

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
        double smoothing = 1e-9 * Enumerable.Range(0, d).Max(j => AI.Statistics.Statistic.CalcVariance([.. features.Select(x => x[j])], population: true));

        Means = new Vector[k];
        Stds = new Vector[k];
        Priors = new Vector(k);
        for (int c = 0; c < k; c++)
        {
            Vector[] members = [.. features.Where((_, i) => classes[i] == c)];
            if (members.Length == 0)
                throw new ArgumentException($"У класса {c} нет ни одного объекта", nameof(classes));

            Means[c] = Vector.Mean(members);
            Stds[c] = new Vector(d);
            for (int j = 0; j < d; j++)
                Stds[c][j] = Math.Sqrt(AI.Statistics.Statistic.CalcVariance([.. members.Select(x => x[j])], population: true) + smoothing);
            Priors[c] = (double)members.Length / n;
        }

        _posterior = null;
    }

    /// <inheritdoc/>
    public void Train(VectorDataset dataset)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        Train([.. dataset.Select(item => item.Features)], [.. dataset.Select(item => item.ClassMark)]);
    }

    [JsonIgnore]
    private Bayesian Posterior
    {
        get
        {
            if (Means.Length == 0)
                throw new InvalidOperationException("Классификатор не обучен. Вызовите Train() перед классификацией.");

            return _posterior ??= new Bayesian(Means.Select((m, c) => (IDistributionWithoutParams)new GaussianDistND(m, Stds[c])), Priors);
        }
    }
}
