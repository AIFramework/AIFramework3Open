using AI.DataStructs.Algebraic;
using AI.ML.Utils.MetricsTools;
using System;

namespace AI.ML.Clustering;

/// <summary>
/// Прежнее имя поиска ближайшего соседа: адаптер на <see cref="NearestNeighbors"/> без своей логики.
/// </summary>
/// <remarks>
/// Прежде здесь было KD-дерево под именем дерева шаров (евклидово расстояние). Теперь поиск — точный перебор канона;
/// при равных расстояниях выбирается точка с меньшим номером. Удаление — в 5.0.
/// </remarks>
[System.Obsolete("Поиск ближайших — NearestNeighbors.TopK (точный). BallTree — адаптер на нём; удаление в 5.0.")]
public class BallTree
{
    private readonly Vector[] _dataset;

    /// <summary>
    /// Набор точек для поиска.
    /// </summary>
    public BallTree(Vector[] dataset)
    {
        _dataset = dataset ?? throw new ArgumentNullException(nameof(dataset));
    }

    /// <summary>
    /// Ближайшая к <paramref name="point"/> точка набора (евклидово расстояние); пустой набор — <c>null</c>.
    /// </summary>
    public Vector NearestNeighbor(Vector point)
    {
        int[] nearest = NearestNeighbors.TopK(_dataset, p => Distances.BaseDist.EuclideanDistance(point, p), 1, out _);

        return nearest.Length == 0 ? null : _dataset[nearest[0]];
    }

    /// <summary>
    /// Расстояние от точки до ближайшего центроида (евклидово); центроидов нет — +∞.
    /// </summary>
    public double NearestDistanceToCentroids(Vector point, Vector[] centroids)
    {
        int[] nearest = NearestNeighbors.TopK(centroids, c => Distances.BaseDist.EuclideanDistance(point, c), 1, out double[] distances);

        return nearest.Length == 0 ? double.PositiveInfinity : distances[nearest[0]];
    }
}

/// <summary>
/// Ветвь дерева гиперсфер
/// </summary>
[Serializable]
[System.Obsolete("Узел устаревшего AI.ML.Clustering.BallTree; дерево больше не строится, удаление в 5.0.")]
public class BallTreeNode
{
    /// <summary>
    /// Точка (центр гиперсферы)
    /// </summary>
    public Vector Point { get; set; }

    /// <summary>
    /// Левое поддерево
    /// </summary>
    public BallTreeNode Left { get; set; }

    /// <summary>
    /// Правое поддерево
    /// </summary>
    public BallTreeNode Right { get; set; }

    /// <summary>
    /// Глубина в дереве (используется для выбора оси)
    /// </summary>
    public int Depth { get; set; }

    /// <summary>
    /// Ветвь дерева гиперсфер
    /// Конструктор, инициализирующий точку
    /// </summary>
    /// <param name="point"></param>
    public BallTreeNode(Vector point)
    {
        Point = point;
    }

    /// <summary>
    /// Ветвь дерева гиперсфер
    /// </summary>
    public BallTreeNode() { }
}
