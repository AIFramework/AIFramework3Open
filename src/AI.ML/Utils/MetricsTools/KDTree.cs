using AI.DataStructs.Algebraic;
using System;
using System.Collections.Generic;

namespace AI.ML.Utils.MetricsTools;

/// <summary>
/// Прежнее имя поиска ближайшего соседа с меткой: адаптер на <see cref="NearestNeighbors"/> без своей логики.
/// </summary>
/// <remarks>
/// Прежде здесь было KD-дерево. Теперь ответ — точный перебор канона; при равных расстояниях выбирается точка с меньшим
/// номером. Дерево больше не строится: <see cref="Root"/> — <c>null</c>. Без <see cref="Dist"/> расстояние евклидово
/// (прежде — исключение). Удаление — в 5.0.
/// </remarks>
[Serializable]
[System.Obsolete("Поиск ближайших — NearestNeighbors.TopK (точный). KDTree — адаптер на нём; удаление в 5.0.")]
public class KDTree
{
    private readonly KDNode[] _nodes;

    /// <summary>
    /// Функция расстояния; <c>null</c> — евклидово.
    /// </summary>
    public Func<Vector, Vector, double> Dist { get; set; }

    /// <summary>
    /// Всегда <c>null</c>: дерево больше не строится.
    /// </summary>
    public KDNode Root { get; private set; }

    /// <summary>
    /// Точки и их метки.
    /// </summary>
    public KDTree(List<IEnumerable<double>> points, List<int> labels)
    {
        _nodes = new KDNode[points.Count];

        for (int i = 0; i < _nodes.Length; i++) _nodes[i] = new KDNode(points[i], labels[i]);
    }

    /// <summary>
    /// Ближайшая точка; <paramref name="best"/> — кандидат, который остаётся ответом, если ни одна точка не ближе.
    /// </summary>
    /// <param name="point">Запрос.</param>
    /// <param name="depth">Не используется (глубина обхода прежнего дерева).</param>
    /// <param name="best">Кандидат или <c>null</c>.</param>
    public KDNode NearestNeighbor(double[] point, int depth = 0, KDNode best = null)
    {
        Func<Vector, Vector, double> dist = Dist ?? Distances.BaseDist.EuclideanDistance;
        Vector query = point;
        int[] nearest = NearestNeighbors.TopK(_nodes, node => dist(query, node.DataVector), 1, out double[] distances);

        if (nearest.Length == 0) return best;
        if (best != null && !(distances[nearest[0]] < dist(query, best.DataVector))) return best;

        return _nodes[nearest[0]];
    }
}
