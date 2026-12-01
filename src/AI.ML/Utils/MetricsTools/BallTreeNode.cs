using AI.DataStructs.Algebraic;
using System;
using System.Collections.Generic;

namespace AI.ML.Utils.MetricsTools;

/// <summary>
/// Прежнее имя поиска k ближайших с метками: адаптер на <see cref="NearestNeighbors"/> без своей логики.
/// </summary>
/// <remarks>
/// Прежде здесь было дерево шаров. Его отсечение по неравенству треугольника неверно с квадратом расстояния (соседи
/// терялись), а точки на одинаковом расстоянии от центра зацикливали построение. Теперь ответ — точный перебор канона
/// с той же функцией расстояния. Дерево больше не строится: <see cref="Center"/>, <see cref="Radius"/>,
/// <see cref="Left"/> и <see cref="Right"/> не заполняются. Удаление — в 5.0.
/// </remarks>
[Serializable]
[System.Obsolete("Поиск ближайших — NearestNeighbors.TopK (точный). BallTreeNode — адаптер на нём; удаление в 5.0.")]
public class BallTreeNode
{
    /// <summary>
    /// Точки.
    /// </summary>
    public List<Vector> Points { get; }

    /// <summary>
    /// Метки точек.
    /// </summary>
    public List<int> Labels { get; }

    /// <summary>
    /// Не заполняется: дерево больше не строится.
    /// </summary>
    public double Radius { get; private set; }

    /// <summary>
    /// Не заполняется: дерево больше не строится.
    /// </summary>
    public Vector Center { get; private set; }

    /// <summary>
    /// Не заполняется: дерево больше не строится.
    /// </summary>
    public BallTreeNode Left { get; private set; }

    /// <summary>
    /// Не заполняется: дерево больше не строится.
    /// </summary>
    public BallTreeNode Right { get; private set; }

    /// <summary>
    /// Функция расстояния.
    /// </summary>
    public Func<Vector, Vector, double> Dist { get; set; }

    /// <summary>
    /// Точки, их метки и функция расстояния.
    /// </summary>
    public BallTreeNode(List<Vector> points, List<int> labels, Func<Vector, Vector, double> dist)
    {
        Points = points;
        Labels = labels;
        Dist = dist;
    }

    /// <summary>
    /// Ничего не делает: поиск — точный перебор, дерево не нужно.
    /// </summary>
    public void BuildTree()
    {
    }

    /// <summary>
    /// k ближайших точек: метка и расстояние, по возрастанию расстояния (при равенстве — меньший номер точки раньше).
    /// </summary>
    public List<(int Label, double Distance)> KNearestNeighbors(Vector point, int k)
    {
        int[] nearest = NearestNeighbors.TopK(Points, p => Dist(point, p), k, out double[] distances);
        var result = new List<(int Label, double Distance)>(nearest.Length);

        foreach (int i in nearest) result.Add((Labels[i], distances[i]));

        return result;
    }
}

/// <summary>
/// Компаратор для SortedList, позволяющий использовать одинаковые ключи
/// </summary>
public class DuplicateKeyComparer<TKey> : IComparer<TKey> where TKey : IComparable
{
    /// <summary>
    /// Метод для работы с дубликатами
    /// </summary>
    /// <param name="x"></param>
    /// <param name="y"></param>
    /// <returns></returns>
    public int Compare(TKey x, TKey y)
    {
        int result = x.CompareTo(y);

        // Если ключи равны, возвращаем 1, чтобы реализовать добавление одинаковых ключей
        if (result == 0) return 1;
        else return result;
    }
}
