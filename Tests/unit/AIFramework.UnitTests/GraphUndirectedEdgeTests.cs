using AI.Algorithms.EWG;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// А1: неориентированное ребро GraphW читается в обе стороны во всех алгоритмах путей (e.Other(v)).
/// </summary>
/// <remarks>
/// Прежде девять алгоритмов брали ребро только как StartV → EndV: AddEdge(1, 0, 5) не давал пути 0 → 1, а на
/// случайных графах стенда разведки 16 из 32 расстояний были неверны (networkx — эталон). Здесь эталон — Флойд —
/// Уоршелл над симметричной матрицей весов, написанный в самом тесте.
/// </remarks>
public sealed class GraphUndirectedEdgeTests
{
    [Fact]
    public void EdgeAddedBackwards_IsReachable()
    {
        var g = new GraphW<Edge>(2);
        g.AddEdge(1, 0, 5);

        var dijkstra = new DijkstraSPath<Edge>(g, 0);

        Assert.Equal(5, dijkstra.Distances[1]);
        Assert.Equal(5, new BellmanFordSP<Edge>(g, 0).Distances[1]);
        Assert.Equal(5, new FloydWarshall<Edge>(g).Dist[0, 1]);
        Assert.Equal(5, new JohnsonAllPairs<Edge>(g).DistanceBetween(0, 1));
        Assert.Equal(5, new AStarSearch<Edge>(g, 0, 1, _ => 0).PathCost);
        Assert.Equal(5, new BidirectionalDijkstra<Edge>(g, 0, 1).PathCost);
        Assert.Equal(5, new FringeSearch<Edge>(g, 0, 1, _ => 0).PathCost);
        Assert.Equal(5, new IDAStarSearch<Edge>(g, 0, 1, _ => 0).PathCost);
        Assert.Equal(5, new YenKShortestPaths<Edge>(g, 0, 1, 1).Paths[0].Cost);
        Assert.Equal([1, 0], new AStarSearch<Edge>(g, 1, 0, _ => 0).GetPath());
    }

    [Fact]
    public void RandomUndirectedGraphs_AllAlgorithmsMatchReference()
    {
        var random = new Random(32);

        for (int trial = 0; trial < 32; trial++)
        {
            int n = 6;
            var g = new GraphW<Edge>(n);
            var reference = new double[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++) reference[i, j] = i == j ? 0 : double.PositiveInfinity;

            for (int e = 0; e < 7; e++)
            {
                int a = random.Next(n), b = random.Next(n);
                if (a == b) continue;
                double w = 1 + random.Next(9);

                // Порядок концов случаен: направление записи не должно влиять на ответ
                g.AddEdge(a, b, w);
                reference[a, b] = reference[b, a] = Math.Min(reference[a, b], w);
            }

            for (int k = 0; k < n; k++)
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                        reference[i, j] = Math.Min(reference[i, j], reference[i, k] + reference[k, j]);

            var floyd = new FloydWarshall<Edge>(g);
            var johnson = new JohnsonAllPairs<Edge>(g);

            for (int s = 0; s < n; s++)
            {
                var dijkstra = new DijkstraSPath<Edge>(g, s);
                var bellman = new BellmanFordSP<Edge>(g, s);

                for (int t = 0; t < n; t++)
                {
                    double expected = double.IsPositiveInfinity(reference[s, t]) ? double.MaxValue : reference[s, t];

                    Assert.Equal(expected, dijkstra.Distances[t]);
                    Assert.Equal(expected, bellman.Distances[t]);
                    Assert.Equal(reference[s, t], NormalizeInfinity(floyd.Dist[s, t]));
                    Assert.Equal(reference[s, t], NormalizeInfinity(johnson.DistanceBetween(s, t)));

                    if (s != t && expected < double.MaxValue)
                    {
                        Assert.Equal(expected, new BidirectionalDijkstra<Edge>(g, s, t).PathCost);
                        Assert.Equal(expected, new AStarSearch<Edge>(g, s, t, _ => 0).PathCost);
                    }
                }
            }
        }
    }

    private static double NormalizeInfinity(double value) => value >= double.MaxValue ? double.PositiveInfinity : value;
}
