using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace AI.ML.Utils.MetricsTools;

/// <summary>
/// Поиск k ближайших — единственная реализация (kNN-классификатор и регрессии AI.KNN, метод эталонов
/// <see cref="Classification.NN"/>, карта Кохонена, устаревшие деревья поиска как адаптеры).
/// </summary>
/// <remarks>
/// Точный перебор: расстояния считает вызывающий, отбор k наименьших — куча за O(n log k). Результат упорядочен по
/// возрастанию расстояния, при равных расстояниях — по возрастанию номера (как устойчивая сортировка, так голосование
/// воспроизводимо). Прежде было две копии кучи (KNNCl и KnnHeap) и дерево шаров, результат которого выбрасывался.
/// </remarks>
public static class NearestNeighbors
{
    /// <summary>
    /// Номера k наименьших значений по возрастанию (при равенстве — меньший номер раньше).
    /// </summary>
    /// <param name="distances">Расстояния до всех точек (или любая величина «чем меньше, тем ближе»).</param>
    /// <param name="k">Сколько соседей; больше числа точек — все.</param>
    public static int[] TopK(ReadOnlySpan<double> distances, int k)
    {
        int n = distances.Length;
        if (k < 0)
            throw new ArgumentOutOfRangeException(nameof(k), "Число соседей не может быть отрицательным");

        k = Math.Min(k, n);
        if (k == 0)
            return [];

        // Max-куча размера k по ключу (расстояние, номер)
        var heap = new int[k];
        for (int i = 0; i < k; i++) heap[i] = i;
        for (int i = (k / 2) - 1; i >= 0; i--) SiftDown(heap, distances, i, k);

        for (int i = k; i < n; i++)
        {
            if (Less(distances, i, heap[0]))
            {
                heap[0] = i;
                SiftDown(heap, distances, 0, k);
            }
        }

        // Выдача по возрастанию: снимаем максимумы с конца
        var sorted = new int[k];
        for (int size = k; size > 0; size--)
        {
            sorted[size - 1] = heap[0];
            heap[0] = heap[size - 1];
            SiftDown(heap, distances, 0, size - 1);
        }

        return sorted;
    }

    /// <summary>
    /// Номера k ближайших точек набора по возрастанию расстояния (при равенстве — меньший номер раньше).
    /// </summary>
    /// <param name="points">Точки.</param>
    /// <param name="distanceTo">Расстояние от запроса до точки.</param>
    /// <param name="k">Сколько соседей; больше числа точек — все точки.</param>
    /// <param name="distances">Расстояния до всех точек, по номерам точек.</param>
    public static int[] TopK<T>(IReadOnlyList<T> points, Func<T, double> distanceTo, int k, out double[] distances)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(distanceTo);

        distances = new double[points.Count];
        for (int i = 0; i < distances.Length; i++) distances[i] = distanceTo(points[i]);

        return TopK(distances, k);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Less(ReadOnlySpan<double> d, int a, int b) => d[a] < d[b] || (d[a] == d[b] && a < b);

    private static void SiftDown(int[] heap, ReadOnlySpan<double> d, int root, int size)
    {
        while (true)
        {
            int largest = root, left = (2 * root) + 1, right = left + 1;
            if (left < size && Less(d, heap[largest], heap[left])) largest = left;
            if (right < size && Less(d, heap[largest], heap[right])) largest = right;
            if (largest == root) return;
            (heap[root], heap[largest]) = (heap[largest], heap[root]);
            root = largest;
        }
    }
}
