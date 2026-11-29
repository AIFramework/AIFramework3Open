using AI.Algorithms.EWG;
using AI.Algorithms.GraphStructure;
using AI.Algorithms.Matching;
using AI.Algorithms.NetworkFlow;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Обходы в глубину без рекурсии: на цепочке из 20 000 вершин прежние рекурсивные версии роняли процесс
/// переполнением стека (исключение не ловится). Ответы на случайных графах сверяются с независимыми решателями.
/// </summary>
public class GraphDeepChainTests
{
    private const int N = 20_000;

    [Fact]
    public void StronglyConnected_OnDeepChain_DoesNotOverflow()
    {
        var chain = new Graph(N);
        for (int i = 0; i + 1 < N; i++)
            chain.AddArc(i, i + 1);

        Assert.Equal(N, new TarjanSCC(chain).Count);
        Assert.Equal(N, new KosarajuSCC(chain).Count);

        chain.AddArc(N - 1, 0);
        Assert.Equal(1, new TarjanSCC(chain).Count);
        Assert.Equal(1, new KosarajuSCC(chain).Count);
    }

    [Fact]
    public void ArticulationBridges_OnDeepPath_DoesNotOverflow()
    {
        var path = new Graph(N);
        for (int i = 0; i + 1 < N; i++)
            path.AddEdge(i, i + 1);

        var result = new ArticulationBridges(path);

        Assert.Equal(N - 1, result.Bridges.Count);
        Assert.Equal(N - 2, result.ArticulationPoints.Count);
    }

    [Fact]
    public void Dinic_OnDeepPath_DoesNotOverflow()
    {
        var network = new FlowNetwork(N);
        for (int i = 0; i + 1 < N; i++)
            network.AddEdge(new FlowEdge(i, i + 1, 1 + i % 3));

        Assert.Equal(1, new Dinic(network, 0, N - 1).MaxFlow);
    }

    [Fact]
    public void Kuhn_OnDeepAugmentingChain_DoesNotOverflow()
    {
        // Левая i < N−1 видит правые i и i+1, последняя — только правую 0: её цепь сдвигает всех предыдущих
        var kuhn = new KuhnMatching(N, N);
        for (int i = 0; i + 1 < N; i++)
        {
            kuhn.AddEdge(i, i);
            kuhn.AddEdge(i, i + 1);
        }
        kuhn.AddEdge(N - 1, 0);

        Assert.Equal(N, kuhn.Solve());
        Assert.Equal(0, kuhn.MatchLeft[N - 1]);
    }

    [Fact]
    public void IterativeTraversals_AgreeWithIndependentSolvers()
    {
        var random = new Random(20_000);

        for (int trial = 0; trial < 200; trial++)
        {
            int v = random.Next(2, 13);

            var directed = new Graph(v);
            var undirected = new Graph(v);
            var edges = new HashSet<(int, int)>();
            for (int k = 0; k < v * 2; k++)
            {
                int a = random.Next(v), b = random.Next(v);
                if (a == b) continue;
                directed.AddArc(a, b);
                if (edges.Add((Math.Min(a, b), Math.Max(a, b))))
                    undirected.AddEdge(a, b);
            }

            var tarjan = new TarjanSCC(directed);
            var kosaraju = new KosarajuSCC(directed);
            Assert.Equal(kosaraju.Count, tarjan.Count);
            for (int a = 0; a < v; a++)
                for (int b = 0; b < v; b++)
                    Assert.Equal(kosaraju.StronglyConnected(a, b), tarjan.StronglyConnected(a, b));

            var cut = new ArticulationBridges(undirected);
            int baseComponents = Components(v, edges, -1, default);
            for (int x = 0; x < v; x++)
            {
                bool expected = Components(v, edges, x, default) > baseComponents;
                Assert.Equal(expected, cut.ArticulationPoints.Contains(x));
            }
            foreach (var e in edges)
            {
                bool expected = Components(v, edges, -1, e) > baseComponents;
                Assert.Equal(expected, cut.Bridges.Contains(e) || cut.Bridges.Contains((e.Item2, e.Item1)));
            }

            var dinicNet = new FlowNetwork(v);
            var karpNet = new FlowNetwork(v);
            foreach (var (a, b) in edges)
            {
                double c = random.Next(1, 10);
                dinicNet.AddEdge(new FlowEdge(a, b, c));
                karpNet.AddEdge(new FlowEdge(a, b, c));
            }
            Assert.Equal(new EdmondsKarp(karpNet, 0, v - 1).MaxFlow, new Dinic(dinicNet, 0, v - 1).MaxFlow, 9);

            int left = random.Next(1, 9), right = random.Next(1, 9);
            var kuhn = new KuhnMatching(left, right);
            var hk = new HopcroftKarp(left, right);
            for (int k = 0; k < left * 2; k++)
            {
                int l = random.Next(left), r = random.Next(right);
                kuhn.AddEdge(l, r);
                hk.AddEdge(l, r);
            }
            int size = kuhn.Solve();
            Assert.Equal(hk.MaxMatching(), size);
            for (int l = 0; l < left; l++)
                if (kuhn.MatchLeft[l] >= 0)
                    Assert.Equal(l, kuhn.MatchRight[kuhn.MatchLeft[l]]);
        }
    }

    /// <summary>Число компонент связности без вершины <paramref name="removed"/> и без ребра <paramref name="cutEdge"/>.</summary>
    private static int Components(int v, HashSet<(int, int)> edges, int removed, (int, int) cutEdge)
    {
        var parent = Enumerable.Range(0, v).ToArray();
        int Find(int x) => parent[x] == x ? x : parent[x] = Find(parent[x]);

        foreach (var e in edges)
        {
            if (e == cutEdge && cutEdge != default) continue;
            if (e.Item1 == removed || e.Item2 == removed) continue;
            parent[Find(e.Item1)] = Find(e.Item2);
        }

        return Enumerable.Range(0, v).Where(x => x != removed).Select(Find).Distinct().Count();
    }
}
