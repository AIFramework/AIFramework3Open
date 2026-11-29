using System;
using System.Collections.Generic;
using AI.Algorithms.EWG;

namespace AI.Algorithms.GraphStructure;

/// <summary>
/// Нахождение точек сочленения и мостов в неориентированном графе
/// на основе алгоритма Тарьяна (DFS с массивами disc и low).
/// </summary>
[Serializable]
public class ArticulationBridges
{
    /// <summary>
    /// Список точек сочленения графа
    /// </summary>
    public List<int> ArticulationPoints { get; }

    /// <summary>
    /// Список мостов графа (пар вершин)
    /// </summary>
    public List<(int U, int V)> Bridges { get; }

    private int _timer;
    private readonly int[] _disc;
    private readonly int[] _low;
    private readonly bool[] _visited;
    private readonly bool[] _isArticulation;
    private readonly Graph _graph;

    /// <summary>
    /// Находит все точки сочленения и мосты в неориентированном графе
    /// </summary>
    /// <param name="graph">Неориентированный граф (построенный с помощью AddEdge)</param>
    public ArticulationBridges(Graph graph)
    {
        _graph = graph;
        int v = graph.V;
        _disc = new int[v];
        _low = new int[v];
        _visited = new bool[v];
        _isArticulation = new bool[v];
        _timer = 0;
        ArticulationPoints = new List<int>();
        Bridges = new List<(int U, int V)>();

        for (int i = 0; i < v; i++)
        {
            if (!_visited[i])
                Dfs(i, -1);
        }

        for (int i = 0; i < v; i++)
        {
            if (_isArticulation[i])
                ArticulationPoints.Add(i);
        }
    }

    /// <summary>
    /// Обход в глубину с явным стеком кадров (прежняя рекурсия роняла процесс на цепочке из 20 000 вершин).
    /// Возврат из ребёнка <c>w</c> в <c>u</c> обновляет низшую точку и проверяет сочленение и мост, как прежде.
    /// </summary>
    private void Dfs(int root, int rootParent)
    {
        var frames = new Stack<(int U, int Parent, IEnumerator<int> Next)>();
        var children = new Dictionary<int, int>();
        Enter(root, rootParent, frames);

        while (frames.Count > 0)
        {
            var (u, parent, next) = frames.Peek();

            if (next.MoveNext())
            {
                int w = next.Current;
                if (!_visited[w])
                {
                    children[u] = children.GetValueOrDefault(u) + 1;
                    Enter(w, u, frames);
                }
                else if (w != parent)
                {
                    _low[u] = Math.Min(_low[u], _disc[w]);
                }
                continue;
            }

            frames.Pop();
            if (frames.Count == 0) break;

            var (p, grandParent, _) = frames.Peek();
            _low[p] = Math.Min(_low[p], _low[u]);

            if (grandParent == -1 && children.GetValueOrDefault(p) > 1)
                _isArticulation[p] = true;

            if (grandParent != -1 && _low[u] >= _disc[p])
                _isArticulation[p] = true;

            if (_low[u] > _disc[p])
                Bridges.Add((p, u));
        }
    }

    private void Enter(int u, int parent, Stack<(int U, int Parent, IEnumerator<int> Next)> frames)
    {
        _visited[u] = true;
        _disc[u] = _low[u] = _timer++;
        frames.Push((u, parent, ((IEnumerable<int>)_graph.Adj(u)).GetEnumerator()));
    }
}
