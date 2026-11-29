using System;
using System.Collections.Generic;
using AI.Algorithms.EWG;

namespace AI.Algorithms.GraphStructure;

/// <summary>
/// Алгоритм Косарайю для нахождения сильно связанных компонент (SCC)
/// ориентированного графа. Выполняет два прохода DFS: первый по исходному графу
/// для определения порядка завершения, второй по обратному графу.
/// </summary>
[Serializable]
public class KosarajuSCC
{
    /// <summary>
    /// Индекс компоненты для каждой вершины
    /// </summary>
    public int[] ComponentId { get; }

    /// <summary>
    /// Количество сильно связанных компонент
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Находит все сильно связанные компоненты в ориентированном графе
    /// </summary>
    /// <param name="graph">Ориентированный граф (построенный с помощью AddArc)</param>
    public KosarajuSCC(Graph graph)
    {
        int v = graph.V;
        ComponentId = new int[v];
        Count = 0;

        for (int i = 0; i < v; i++)
            ComponentId[i] = -1;

        // Первый проход: DFS по исходному графу, сохраняем порядок завершения
        bool[] visited = new bool[v];
        Stack<int> finishOrder = new Stack<int>();

        for (int i = 0; i < v; i++)
        {
            if (!visited[i])
                DfsFirst(graph, i, visited, finishOrder);
        }

        // Построение обратного графа
        Graph reversed = BuildReverse(graph);

        // Второй проход: DFS по обратному графу в порядке убывания времени завершения
        while (finishOrder.Count > 0)
        {
            int u = finishOrder.Pop();
            if (ComponentId[u] == -1)
            {
                DfsSecond(reversed, u);
                Count++;
            }
        }
    }

    /// <summary>
    /// Порядок завершения обхода в глубину — с явным стеком кадров (прежняя рекурсия роняла процесс на цепочке
    /// из 20 000 вершин).
    /// </summary>
    private static void DfsFirst(Graph graph, int root, bool[] visited, Stack<int> finishOrder)
    {
        var frames = new Stack<(int U, IEnumerator<int> Next)>();
        visited[root] = true;
        frames.Push((root, ((IEnumerable<int>)graph.Adj(root)).GetEnumerator()));

        while (frames.Count > 0)
        {
            var (u, next) = frames.Peek();

            if (next.MoveNext())
            {
                int w = next.Current;
                if (!visited[w])
                {
                    visited[w] = true;
                    frames.Push((w, ((IEnumerable<int>)graph.Adj(w)).GetEnumerator()));
                }
                continue;
            }

            frames.Pop();
            finishOrder.Push(u);
        }
    }

    /// <summary>Метит компоненту обходом с явным стеком: порядок посещения внутри компоненты не важен.</summary>
    private void DfsSecond(Graph reversed, int root)
    {
        var pending = new Stack<int>();
        ComponentId[root] = Count;
        pending.Push(root);

        while (pending.Count > 0)
        {
            int u = pending.Pop();
            foreach (int w in reversed.Adj(u))
            {
                if (ComponentId[w] == -1)
                {
                    ComponentId[w] = Count;
                    pending.Push(w);
                }
            }
        }
    }

    private static Graph BuildReverse(Graph original)
    {
        Graph rev = new Graph(original.V);
        for (int i = 0; i < original.V; i++)
        {
            foreach (int w in original.Adj(i))
            {
                rev.AddArc(w, i);
            }
        }
        return rev;
    }

    /// <summary>
    /// Проверяет, находятся ли две вершины в одной сильно связанной компоненте
    /// </summary>
    /// <param name="u">Первая вершина</param>
    /// <param name="v">Вторая вершина</param>
    /// <returns>true, если вершины сильно связаны</returns>
    public bool StronglyConnected(int u, int v)
    {
        return ComponentId[u] == ComponentId[v];
    }
}
