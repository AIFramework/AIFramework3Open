//MIT License

//Copyright (c) 2019 T.Yoshimura

//Permission is hereby granted, free of charge, to any person obtaining a copy
//of this software and associated documentation files (the "Software"), to deal
//in the Software without restriction, including without limitation the rights
//to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
//copies of the Software, and to permit persons to whom the Software is
//furnished to do so, subject to the following conditions:

//The above copyright notice and this permission notice shall be included in all
//copies or substantial portions of the Software.

//THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
//IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
//FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
//AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
//LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
//OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
//SOFTWARE.

using AI.DataStructs.Algebraic;
using AI.ML.DataHandling.DataSets;
using System;
using System.Collections.Generic;
using System.Linq;


namespace AI.ML.Clustering;


/// <summary>Алгоритм k-means</summary>
[Serializable]
public class KMeans : IClustering
{
    /// <summary>
    /// Центроиды
    /// </summary>
    public Vector[] Centroids { get; protected set; }
    /// <summary>
    /// Максимальное число циклов
    /// </summary>
    public int MaxCount { get; set; } = int.MaxValue;

    /// <summary>K-Mean</summary>
    /// <param name="clusterCount">Количество кластеров</param>
    public KMeans(int clusterCount)
    {
        if (clusterCount <= 1)
        {
            throw new ArgumentException(nameof(clusterCount));
        }

        GroupCount = clusterCount;
    }

    /// <summary>Количество кластеров</summary>
    public int GroupCount
    {
        get; private set;
    }

    /// <summary>Размерность данных</summary>
    public int DimensionOfData
    {
        get; private set;
    }

    /// <summary>Цендроиды кластеров (устаревший алиас)</summary>
    [System.Obsolete("Используйте Centroids")]
    public Vector[] Сentroids => Centroids;

    /// <summary>
    /// Функция измерения расстояния
    /// </summary>
    public Func<Vector, Vector, double> DistanceFunction { get; set; } = Distances.BaseDist.EuclideanDistance;

    /// <summary>
    /// Массив кластеров
    /// </summary>
    public Cluster[] Clusters
    {
        get
        {
            Cluster[] cls = new Cluster[Centroids.Length];

            for (int i = 0; i < Centroids.Length; i++)
            {
                cls[i] = new Cluster
                {
                    Centr = Centroids[i],
                    Dataset = new Vector[] { Centroids[i] }
                };
            }

            return cls;
        }
    }

    /// <summary>Классификация вектора</summary>
    /// <param name="vector">Вектор</param>
    public int Classify(Vector vector)
    {
        return NearestVector(vector);
    }

    /// <summary>Классификация векторов</summary>
    /// <param name="vectors">Векторы</param>
    public int[] Classify(IEnumerable<Vector> vectors)
    {
        return vectors.Select((vector) => Classify(vector)).ToArray();
    }

    /// <summary>
    /// Обучение: начальные центры k-means++ (канон ядра <see cref="AI.Statistics.MixtureModeling.KMeansPlusPlus"/>, выбор по
    /// D²), затем алгоритм Ллойда до неподвижных меток или <see cref="MaxCount"/> итераций — как sklearn
    /// <c>KMeans(algorithm="lloyd")</c>.
    /// </summary>
    /// <remarks>
    /// Прежде флаг остановки перезаписывала каждая точка (решала последняя), центры второго и далее выбирались по D, а
    /// не по D², пустой кластер давал NaN. Пустой кластер теперь получает точку, дальше всех отстоящую от своего центра
    /// (как в sklearn).
    /// </remarks>
    /// <param name="dataset">Векторы</param>
    /// <param name="seed">Зерно генератора начальных центров</param>
    public void Train(Vector[] dataset, int seed = 10)
    {
        Initialize();
        ArgumentNullException.ThrowIfNull(dataset);
        if (dataset.Length == 0)
            throw new ArgumentException("Пустая выборка", nameof(dataset));

        int vectorDim = dataset[0].Count;
        ValidateData(vectorDim, dataset);
        DimensionOfData = vectorDim;

        var random = new Random(seed);
        Centroids = AI.Statistics.MixtureModeling.KMeansPlusPlus.Seed(dataset, GroupCount, random);

        int n = dataset.Length;
        var labels = new int[n];
        for (int i = 0; i < n; i++)
            labels[i] = NearestVector(dataset[i]);

        Iterations = 0;
        while (Iterations < MaxCount)
        {
            Iterations++;
            Centroids = Means(dataset, labels);

            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                int label = NearestVector(dataset[i]);
                if (label != labels[i])
                {
                    labels[i] = label;
                    changed = true;
                }
            }

            if (!changed)
                break;
        }

        Inertia = 0;
        for (int i = 0; i < n; i++)
            Inertia += AI.Distances.BaseDist.SquaredEuclidean(dataset[i], Centroids[labels[i]]);
    }

    /// <summary>Сумма квадратов расстояний точек обучающей выборки до своих центров (inertia_ в sklearn).</summary>
    public double Inertia { get; private set; }

    /// <summary>Число итераций Ллойда последнего обучения (n_iter_ в sklearn).</summary>
    public int Iterations { get; private set; }

    /// <summary>
    /// Доучивание на одном векторе: ближайший центр сдвигается к нему, c ← c + lr·(x − c)
    /// (прежде было c ← c + lr·x — центр уезжал от данных).
    /// </summary>
    /// <param name="vect">Вектор</param>
    /// <param name="lr">Скорость обучения</param>
    public void OnlineTuning(Vector vect, double lr = 0.01)
    {
        int index = Classify(vect);
        Centroids[index] += lr * (vect - Centroids[index]);
    }

    /// <summary>Центры кластеров по меткам; пустой кластер получает самую далёкую от своего центра точку</summary>
    private Vector[] Means(Vector[] dataset, int[] labels)
    {
        var sums = new Vector[GroupCount];
        var counts = new int[GroupCount];
        for (int c = 0; c < GroupCount; c++)
            sums[c] = new Vector(DimensionOfData);

        for (int i = 0; i < dataset.Length; i++)
        {
            sums[labels[i]] += dataset[i];
            counts[labels[i]]++;
        }

        for (int c = 0; c < GroupCount; c++)
        {
            if (counts[c] > 0)
            {
                sums[c] /= counts[c];
                continue;
            }

            int farthest = 0;
            double worst = -1;
            for (int i = 0; i < dataset.Length; i++)
            {
                double d = AI.Distances.BaseDist.SquaredEuclidean(dataset[i], Centroids[labels[i]]);
                if (d > worst)
                {
                    worst = d;
                    farthest = i;
                }
            }

            sums[c] = dataset[farthest].Clone();
            labels[farthest] = c;
        }

        return sums;
    }

    /// <summary>Инизиализация</summary>
    public void Initialize()
    {
        Centroids = null;
    }

    /// <summary>Ближайший вектор</summary>
    protected int NearestVector(Vector vector)
    {
        double minDist = double.PositiveInfinity;
        int indexClass = 0;

        for (int clusterIndex = 0; clusterIndex < Centroids.Length; clusterIndex++)
        {
            double dist = DistanceFunction(vector, Centroids[clusterIndex]);
            if (dist < minDist)
            {
                minDist = dist;
                indexClass = clusterIndex;
            }
        }

        return indexClass;
    }

    /// <summary>Validate the sample</summary>
    private void ValidateData(int vectorDim, Vector[] vectors)
    {
        if (vectorDim < 1)
            throw new ArgumentException(nameof(vectorDim));

        if (vectors == null)
            throw new ArgumentNullException(nameof(vectors));

        if (vectors.Length < GroupCount)
            throw new ArgumentException(nameof(vectors));

        foreach (Vector vector in vectors)
            if (vector.Count != vectorDim)
                throw new ArgumentException(nameof(vectors));

    }
}
