using System;
using System.Collections.Generic;

namespace AI.Algorithms.Matching;

/// <summary>
/// Алгоритм Куна для нахождения максимального паросочетания
/// в двудольном графе методом увеличивающих путей
/// </summary>
[Serializable]
public class KuhnMatching
{
    private readonly int _leftSize;
    private readonly int _rightSize;
    private readonly List<int>[] _adj;
    private bool[] _used;

    /// <summary>
    /// Паросочетание левых вершин: MatchLeft[i] — индекс правой вершины (-1, если не сопоставлена)
    /// </summary>
    public int[] MatchLeft { get; private set; }

    /// <summary>
    /// Паросочетание правых вершин: MatchRight[j] — индекс левой вершины (-1, если не сопоставлена)
    /// </summary>
    public int[] MatchRight { get; private set; }

    /// <summary>
    /// Создаёт экземпляр для двудольного графа
    /// </summary>
    /// <param name="leftSize">Число вершин левой доли</param>
    /// <param name="rightSize">Число вершин правой доли</param>
    public KuhnMatching(int leftSize, int rightSize)
    {
        _leftSize = leftSize;
        _rightSize = rightSize;
        _adj = new List<int>[leftSize];
        for (int i = 0; i < leftSize; i++)
            _adj[i] = new List<int>();

        MatchLeft = new int[leftSize];
        MatchRight = new int[rightSize];

        for (int i = 0; i < leftSize; i++) MatchLeft[i] = -1;
        for (int i = 0; i < rightSize; i++) MatchRight[i] = -1;
    }

    /// <summary>
    /// Добавляет ребро между левой и правой вершинами
    /// </summary>
    /// <param name="l">Индекс левой вершины</param>
    /// <param name="r">Индекс правой вершины</param>
    public void AddEdge(int l, int r)
    {
        _adj[l].Add(r);
    }

    /// <summary>
    /// Находит максимальное паросочетание
    /// </summary>
    /// <returns>Размер максимального паросочетания</returns>
    public int Solve()
    {
        int result = 0;

        // Повторный вызов решает задачу заново, а не достраивает прежнее паросочетание
        Array.Fill(MatchLeft, -1);
        Array.Fill(MatchRight, -1);

        for (int v = 0; v < _leftSize; v++)
        {
            _used = new bool[_rightSize];
            if (TryKuhn(v))
                result++;
        }

        return result;
    }

    /// <summary>
    /// Поиск увеличивающей цепи из левой вершины с явным стеком кадров (прежняя рекурсия роняла процесс на цепочке
    /// из 20 000 вершин). Кадр — левая вершина и позиция следующего ребра; ребро, по которому спустились, — предыдущее.
    /// </summary>
    private bool TryKuhn(int root)
    {
        var frames = new Stack<(int V, int Index)>();
        frames.Push((root, 0));

        while (frames.Count > 0)
        {
            var (v, i) = frames.Pop();
            List<int> adj = _adj[v];

            while (i < adj.Count)
            {
                int to = adj[i++];
                if (_used[to]) continue;
                _used[to] = true;

                if (MatchRight[to] == -1)
                {
                    Match(v, to);
                    foreach (var (pv, pi) in frames)
                        Match(pv, _adj[pv][pi - 1]);
                    return true;
                }

                frames.Push((v, i));
                frames.Push((MatchRight[to], 0));
                break;
            }
        }

        return false;
    }

    private void Match(int left, int right)
    {
        MatchLeft[left] = right;
        MatchRight[right] = left;
    }
}
