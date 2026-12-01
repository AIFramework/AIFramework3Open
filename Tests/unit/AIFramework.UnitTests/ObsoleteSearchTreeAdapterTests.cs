using System;
using System.Collections.Generic;
using System.Linq;
using AI.DataStructs.Algebraic;
using AI.ML.Utils.MetricsTools;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Устаревшие деревья поиска — адаптеры на <see cref="NearestNeighbors"/> (волна 6, № 80, решение владельца): старые
/// имена отдают точный ответ, сверка с перебором «расстояние, затем номер».
/// </summary>
public sealed class ObsoleteSearchTreeAdapterTests
{
    private static Vector[] Cloud(int count, int dim, int seed, bool grid = false)
    {
        var rng = new Random(seed);

        // Сетка даёт много равных расстояний: прежнее дерево шаров на них зацикливало построение.
        return [.. Enumerable.Range(0, count).Select(_ => new Vector([.. Enumerable.Range(0, dim).Select(_ => grid ? rng.Next(3) : rng.NextDouble())]))];
    }

    private static int[] BruteForce(IReadOnlyList<Vector> points, Func<Vector, double> distanceTo, int k) =>
        [.. Enumerable.Range(0, points.Count).OrderBy(i => distanceTo(points[i])).ThenBy(i => i).Take(k)];

    private static double Squared(Vector a, Vector b)
    {
        double sum = 0;
        for (int i = 0; i < a.Count; i++) sum += (a[i] - b[i]) * (a[i] - b[i]);
        return sum;
    }

#pragma warning disable CS0618 // проверяются сами адаптеры
    /// <summary>
    /// Прежнее дерево шаров с квадратом расстояния отсекало ветви по неравенству треугольника, которое для квадрата
    /// неверно, и теряло соседей. Адаптер отвечает как точный перебор — с любой функцией расстояния.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BallTreeNode_KNearest_IsExact(bool grid)
    {
        for (int seed = 0; seed < 20; seed++)
        {
            Vector[] points = Cloud(60, 3, seed, grid);
            List<int> labels = [.. Enumerable.Range(0, points.Length).Select(i => 1000 + i)];
            var node = new BallTreeNode([.. points], labels, Squared);
            node.BuildTree();
            Vector query = Cloud(1, 3, 100 + seed, grid)[0];

            List<(int Label, double Distance)> found = node.KNearestNeighbors(query, 7);
            int[] expected = BruteForce(points, p => Squared(query, p), 7);

            Assert.Equal(expected.Select(i => labels[i]), found.Select(f => f.Label));
            Assert.Equal(expected.Select(i => Squared(query, points[i])), found.Select(f => f.Distance));
        }
    }

    [Fact]
    public void KDTree_Nearest_IsExact_AndKeepsCloserCandidate()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            Vector[] points = Cloud(50, 2, seed, grid: seed % 2 == 0);
            var tree = new KDTree([.. points.Select(p => (IEnumerable<double>)p.ToArray())], [.. Enumerable.Range(0, points.Length)]);
            Vector query = Cloud(1, 2, 200 + seed)[0];

            KDNode nearest = tree.NearestNeighbor(query.ToArray());

            Assert.Equal(BruteForce(points, p => AI.Distances.BaseDist.EuclideanDistance(query, p), 1)[0], nearest.Label);
            Assert.Null(tree.Root);
        }

        var single = new KDTree([new double[] { 5, 5 }], [7]) { Dist = Squared };
        var closer = new KDNode(new double[] { 0, 0 }, 1);
        Assert.Same(closer, single.NearestNeighbor([0.1, 0], best: closer));
        Assert.Equal(7, single.NearestNeighbor([5, 5.1], best: closer).Label);
    }

    [Fact]
    public void ClusteringBallTree_Nearest_IsExact()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            Vector[] points = Cloud(40, 4, seed, grid: seed % 2 == 1);
            var tree = new AI.ML.Clustering.BallTree(points);
            Vector query = Cloud(1, 4, 300 + seed)[0];
            Func<Vector, double> euclid = p => AI.Distances.BaseDist.EuclideanDistance(query, p);

            Assert.Same(points[BruteForce(points, euclid, 1)[0]], tree.NearestNeighbor(query));
            Assert.Equal(points.Min(euclid), tree.NearestDistanceToCentroids(query, points));
        }

        Assert.Equal(double.PositiveInfinity, new AI.ML.Clustering.BallTree([]).NearestDistanceToCentroids(new Vector(1.0), []));
    }
#pragma warning restore CS0618
}
