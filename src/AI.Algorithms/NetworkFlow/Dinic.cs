using System;
using System.Collections.Generic;

namespace AI.Algorithms.NetworkFlow;

/// <summary>
/// Алгоритм Диница для нахождения максимального потока
/// (построение слоистой сети + блокирующий поток)
/// </summary>
[Serializable]
public class Dinic
{
    private readonly FlowNetwork _network;
    private readonly int _s;
    private readonly int _t;
    private int[] _level;
    private int[] _iter;

    /// <summary>
    /// Значение максимального потока
    /// </summary>
    public double MaxFlow { get; private set; }

    /// <summary>
    /// Вычисляет максимальный поток из s в t алгоритмом Диница
    /// </summary>
    /// <param name="network">Сеть потоков</param>
    /// <param name="s">Исток</param>
    /// <param name="t">Сток</param>
    public Dinic(FlowNetwork network, int s, int t)
    {
        _network = network;
        _s = s;
        _t = t;
        _level = new int[network.V];
        _iter = new int[network.V];
        MaxFlow = 0.0;

        // Исток, совпадающий со стоком, иначе давал бы бесконечную «доставку» без рёбер
        if (s == t)
            return;

        while (BuildLevelGraph())
        {
            Array.Clear(_iter, 0, _iter.Length);
            double pushed;
            while ((pushed = SendFlow(_s, double.MaxValue)) > 0)
                MaxFlow += pushed;
        }
    }

    private bool BuildLevelGraph()
    {
        for (int i = 0; i < _level.Length; i++)
            _level[i] = -1;

        _level[_s] = 0;
        Queue<int> queue = new Queue<int>();
        queue.Enqueue(_s);

        while (queue.Count > 0)
        {
            int v = queue.Dequeue();
            foreach (FlowEdge e in _network.Adj(v))
            {
                int w = e.Other(v);
                if (_level[w] < 0 && e.ResidualCapacityTo(w) > 0)
                {
                    _level[w] = _level[v] + 1;
                    queue.Enqueue(w);
                }
            }
        }

        return _level[_t] >= 0;
    }

    /// <summary>
    /// Один увеличивающий путь в слоистой сети: спуск по указателям <c>_iter</c> с явным путём вместо рекурсии
    /// (прежняя рекурсия роняла процесс на пути из 20 000 вершин). Тупиковая вершина отбрасывается сдвигом указателя
    /// родителя, как при возврате нуля из рекурсивного вызова.
    /// </summary>
    private double SendFlow(int source, double pushed)
    {
        var path = new List<FlowEdge>();
        int v = source;

        while (true)
        {
            if (v == _t)
                return Augment(source, path, pushed);

            List<FlowEdge> adj = _network.Adj(v);
            bool advanced = false;

            for (; _iter[v] < adj.Count; _iter[v]++)
            {
                FlowEdge e = adj[_iter[v]];
                int w = e.Other(v);
                if (_level[w] == _level[v] + 1 && e.ResidualCapacityTo(w) > 0)
                {
                    path.Add(e);
                    v = w;
                    advanced = true;
                    break;
                }
            }

            if (advanced) continue;
            if (path.Count == 0) return 0;

            FlowEdge back = path[^1];
            path.RemoveAt(path.Count - 1);
            v = back.Other(v);
            _iter[v]++;
        }
    }

    private static double Augment(int source, List<FlowEdge> path, double pushed)
    {
        double d = pushed;
        int x = source;
        foreach (FlowEdge e in path)
        {
            int w = e.Other(x);
            d = Math.Min(d, e.ResidualCapacityTo(w));
            x = w;
        }

        x = source;
        foreach (FlowEdge e in path)
        {
            int w = e.Other(x);
            e.AddFlowTo(w, d);
            x = w;
        }

        return d;
    }
}
