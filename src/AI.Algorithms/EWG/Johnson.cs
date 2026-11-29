using System;
using System.Collections.Generic;

namespace AI.Algorithms.EWG;

/// <summary>
/// Алгоритм Джонсона для поиска кратчайших путей между всеми парами вершин.
/// Использует Беллмана-Форда для перевзвешивания и Дейкстру для каждой вершины.
/// </summary>
[Serializable]
public class JohnsonAllPairs<T> where T : BaseEdge, new()
{
    /// <summary>
    /// Деревья кратчайших путей для каждой исходной вершины
    /// </summary>
    public ShortestPathTree<T>[] Trees { get; }

    /// <summary>
    /// Признак наличия отрицательного цикла
    /// </summary>
    public bool HasNegativeCycle { get; }

    /// <summary>
    /// Алгоритм Джонсона
    /// </summary>
    /// <param name="graph">Взвешенный граф</param>
    public JohnsonAllPairs(GraphW<T> graph)
    {
        int V = graph.V;

        GraphW<T> augmented = new GraphW<T>(V + 1);

        // Каждое ребро — дуга от вершины, в чьём списке оно лежит, к другому концу: неориентированное даёт две дуги
        for (int v = 0; v < V; v++)
            foreach (T e in graph.AdjEW(v))
                augmented.AddArce(v, e.Other(v), e.W);

        for (int v = 0; v < V; v++)
            augmented.AddArce(V, v, 0);

        BellmanFordSP<T> bf = new BellmanFordSP<T>(augmented, V);

        if (bf.HasNegativeCycle)
        {
            HasNegativeCycle = true;
            return;
        }

        double[] h = bf.Distances;

        // Перевзвешенные дуги помнят исходные: деревья путей отдают рёбра с настоящими весами
        GraphW<T> reweighted = new GraphW<T>(V);
        var original = new Dictionary<T, T>(ReferenceEqualityComparer.Instance);
        for (int v = 0; v < V; v++)
            foreach (T e in graph.AdjEW(v))
            {
                int w = e.Other(v);
                T shifted = new T() { StartV = v, EndV = w, W = e.W + h[v] - h[w] };
                reweighted.AddArceW(shifted);
                original[shifted] = e;
            }

        Trees = new ShortestPathTree<T>[V];
        for (int s = 0; s < V; s++)
        {
            DijkstraSPath<T> dijkstra = new DijkstraSPath<T>(reweighted, s);

            double[] adjusted = new double[V];
            T[] edges = new T[V];
            for (int v = 0; v < V; v++)
            {
                if (dijkstra.Distances[v] < double.MaxValue)
                    adjusted[v] = dijkstra.Distances[v] - h[s] + h[v];
                else
                    adjusted[v] = double.MaxValue;

                if (dijkstra.Edges[v] != null)
                    edges[v] = original[dijkstra.Edges[v]];
            }

            Trees[s] = new ShortestPathTree<T>(edges, adjusted);
        }
    }

    /// <summary>
    /// Кратчайшее расстояние между двумя вершинами
    /// </summary>
    /// <param name="u">Начальная вершина</param>
    /// <param name="v">Конечная вершина</param>
    /// <returns></returns>
    public double DistanceBetween(int u, int v)
    {
        if (HasNegativeCycle) return double.NaN;
        return Trees[u].DistanceTo(v);
    }
}
