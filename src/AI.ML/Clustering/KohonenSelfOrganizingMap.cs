using AI.DataStructs.Algebraic;
using AI.Extensions;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.ML.Clustering;

/// <summary>
/// Самоорганизующаяся карта Кохонена (SOM) на прямоугольной сетке нейронов.
/// </summary>
/// <remarks>
/// <para>Нейроны стоят в узлах сетки Rows × Columns; у каждого — вектор весов в пространстве данных (<see cref="Centroids"/>).
/// Шаг обучения на объекте x: победитель c — нейрон с ближайшими весами; каждый нейрон j сдвигается к x на
/// η(t)·h(c, j)·(x − wⱼ), где h = exp(−d²/(2σ(t)²)) — гауссова функция соседства по расстоянию d между узлами сетки.
/// Шаг η и радиус σ убывают от начальных значений к конечным по геометрическому закону за всё обучение
/// (<see cref="Steps"/> эпох по перемешанной выборке). Поэтому соседние узлы карты отображаются в соседние области
/// данных — то, что отличает SOM от онлайнового k-средних.</para>
/// <para>Прежняя реализация была онлайновым k-средних с «отталкиванием» проигравших: функции соседства не было,
/// классификация шла по скалярному произведению со смещением, а не по ближайшему весу.</para>
/// </remarks>
[Serializable]
public class KohonenNet : IClustering
{
    /// <summary>Метрика поиска победителя.</summary>
    public Func<Vector, Vector, double> DistanceFunction { get; set; } = Distances.BaseDist.EuclideanDistance;

    /// <summary>Веса нейронов в пространстве данных, по строкам сетки.</summary>
    public Vector[] Centroids { get; set; }

    /// <summary>Не используется: классификация — по ближайшему весу.</summary>
    [Obsolete("Не используется: классификация SOM — по ближайшему весу нейрона.")]
    public Vector bias;

    /// <summary>Число эпох обучения.</summary>
    public int Steps { get; set; } = 50;

    /// <summary>Начальный шаг обучения η₀.</summary>
    public double Eta0 { get; set; } = 0.5;

    /// <summary>Конечный шаг обучения.</summary>
    public double EtaFinal { get; set; } = 0.01;

    /// <summary>Начальный радиус соседства σ₀ (в шагах сетки); не больше 0 — половина большей стороны сетки.</summary>
    public double Sigma0 { get; set; }

    /// <summary>Конечный радиус соседства.</summary>
    public double SigmaFinal { get; set; } = 0.5;

    /// <summary>Строк сетки.</summary>
    public int Rows { get; }

    /// <summary>Столбцов сетки.</summary>
    public int Columns { get; }

    /// <summary>Не используется (прежняя внутренняя нормировка).</summary>
    [Obsolete("Не используется: карта обучается в исходных координатах.")]
    public Vector Mean { get; private set; }

    /// <summary>Не используется (прежняя внутренняя нормировка).</summary>
    [Obsolete("Не используется: карта обучается в исходных координатах.")]
    public Vector Std { get; private set; }

    private readonly Random _rnd;

    /// <inheritdoc/>
    public Cluster[] Clusters => [.. Centroids.Select(c => new Cluster { Centr = c, Dataset = [c] })];

    /// <summary>Карта-цепочка из <paramref name="clusters"/> нейронов (сетка 1 × clusters).</summary>
    /// <param name="clusters">Число нейронов.</param>
    /// <param name="inpDim">Размерность данных.</param>
    /// <param name="seed">Зерно генератора (начальные веса и порядок объектов).</param>
    public KohonenNet(int clusters, int inpDim, int seed = 1) : this(1, clusters, inpDim, seed)
    {
    }

    /// <summary>Карта на сетке rows × columns.</summary>
    /// <param name="rows">Строк сетки.</param>
    /// <param name="columns">Столбцов сетки.</param>
    /// <param name="inpDim">Размерность данных.</param>
    /// <param name="seed">Зерно генератора.</param>
    public KohonenNet(int rows, int columns, int inpDim, int seed)
    {
        if (rows < 1 || columns < 1)
            throw new ArgumentOutOfRangeException(nameof(rows), "Сетка должна содержать хотя бы один нейрон");

        Rows = rows;
        Columns = columns;
        _rnd = new Random(seed);
        Centroids = [.. Enumerable.Range(0, rows * columns).Select(_ => new Vector(inpDim))];
    }

    /// <summary>Номер нейрона-победителя (ближайшие веса).</summary>
    /// <param name="vector">Объект.</param>
    public int Classify(Vector vector)
    {
        var distances = new double[Centroids.Length];
        for (int j = 0; j < distances.Length; j++)
            distances[j] = DistanceFunction(vector, Centroids[j]);
        return AI.ML.Utils.MetricsTools.NearestNeighbors.TopK(distances, 1)[0];
    }

    /// <inheritdoc/>
    public int[] Classify(IEnumerable<Vector> vectors) => [.. vectors.Select(Classify)];

    /// <summary>Узел сетки нейрона: (строка, столбец).</summary>
    /// <param name="unit">Номер нейрона.</param>
    public (int Row, int Column) GridPosition(int unit) => (unit / Columns, unit % Columns);

    /// <summary>
    /// Онлайновый шаг на одном объекте с конечными η и σ (дообучение) и номер победителя после шага.
    /// </summary>
    /// <param name="vect">Объект.</param>
    public int ClassifyAndTrain(Vector vect)
    {
        Update(vect, EtaFinal, SigmaFinal);
        return Classify(vect);
    }

    /// <summary>
    /// Обучение: веса — случайные объекты выборки, затем <see cref="Steps"/> эпох по перемешанной выборке с убывающими
    /// η и σ.
    /// </summary>
    /// <param name="datasetInp">Объекты.</param>
    /// <param name="param">Не используется (параметр интерфейса).</param>
    public void Train(Vector[] datasetInp, int param)
    {
        ArgumentNullException.ThrowIfNull(datasetInp);
        if (datasetInp.Length == 0)
            throw new ArgumentException("Пустая выборка", nameof(datasetInp));

        for (int j = 0; j < Centroids.Length; j++)
            Centroids[j] = datasetInp[_rnd.Next(datasetInp.Length)].Clone();

        double sigma0 = Sigma0 > 0 ? Sigma0 : Math.Max(1.0, Math.Max(Rows, Columns) / 2.0);
        int[] order = [.. Enumerable.Range(0, datasetInp.Length)];
        long total = (long)Math.Max(1, Steps) * datasetInp.Length, t = 0;

        for (int epoch = 0; epoch < Steps; epoch++)
        {
            order.Shuffle(_rnd);
            foreach (int i in order)
            {
                double fraction = (double)t++ / Math.Max(1, total - 1);
                double eta = Eta0 * Math.Pow(EtaFinal / Eta0, fraction);
                double sigma = sigma0 * Math.Pow(SigmaFinal / sigma0, fraction);
                Update(datasetInp[i], eta, sigma);
            }
        }
    }

    /// <summary>Веса нейронов (карта обучается в исходных координатах).</summary>
    public Vector[] GetOriginalCentroids() => Centroids;

    private void Update(Vector x, double eta, double sigma)
    {
        var (bmuRow, bmuColumn) = GridPosition(Classify(x));
        double twoSigma2 = 2 * sigma * sigma;
        for (int j = 0; j < Centroids.Length; j++)
        {
            var (row, column) = GridPosition(j);
            double d2 = ((row - bmuRow) * (row - bmuRow)) + ((column - bmuColumn) * (column - bmuColumn));
            double h = Math.Exp(-d2 / twoSigma2);
            if (h < 1e-12)
                continue;

            Centroids[j] += eta * h * (x - Centroids[j]);
        }
    }
}
