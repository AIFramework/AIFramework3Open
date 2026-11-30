using AI.DataStructs.Algebraic;
using System;
using System.Collections.Generic;

namespace AI.Statistics.MixtureModeling;

/// <summary>
/// Начальные центры k-means++ (Артур и Васильвицкий, 2007) — единственная реализация: k-средних AI.ML и смеси EM
/// берут её.
/// </summary>
/// <remarks>
/// Первый центр — случайная точка; каждый следующий выбирается с вероятностью, пропорциональной D² — квадрату
/// евклидова расстояния до ближайшего уже выбранного центра (не D: прежняя копия в KMeans брала расстояние без квадрата
/// и теряла гарантию O(log k)). Если все точки совпали с центрами, недостающие берутся случайно.
/// </remarks>
public static class KMeansPlusPlus
{
    /// <summary>
    /// k начальных центров (копии точек выборки).
    /// </summary>
    /// <param name="data">Точки одной размерности.</param>
    /// <param name="k">Число центров, от 1 до числа точек.</param>
    /// <param name="rng">Генератор.</param>
    public static Vector[] Seed(IReadOnlyList<Vector> data, int k, Random rng)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(rng);
        int n = data.Count;
        if (k < 1 || k > n)
            throw new ArgumentOutOfRangeException(nameof(k), $"Число центров должно быть от 1 до {n}");

        Vector[] centers = new Vector[k];
        double[] d2 = new double[n];

        int firstIdx = rng.Next(n);
        centers[0] = data[firstIdx].Clone();
        for (int i = 0; i < n; i++) d2[i] = AI.Distances.BaseDist.SquaredEuclidean(data[i], centers[0]);

        for (int c = 1; c < k; c++)
        {
            double total = 0;
            for (int i = 0; i < n; i++) total += d2[i];
            if (total <= 0)
            {
                // все точки уже совпадают с выбранными центрами — добираем случайными
                centers[c] = data[rng.Next(n)].Clone();
                continue;
            }

            double u = rng.NextDouble() * total;
            double acc = 0;
            int picked = n - 1;
            for (int i = 0; i < n; i++)
            {
                acc += d2[i];
                if (acc >= u) { picked = i; break; }
            }

            centers[c] = data[picked].Clone();
            for (int i = 0; i < n; i++)
            {
                double cand = AI.Distances.BaseDist.SquaredEuclidean(data[i], centers[c]);
                if (cand < d2[i]) d2[i] = cand;
            }
        }

        return centers;
    }
}
