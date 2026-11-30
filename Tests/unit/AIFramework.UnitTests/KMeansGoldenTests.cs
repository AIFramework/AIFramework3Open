using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.ML.Clustering;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// k-средних против sklearn <c>KMeans(algorithm="lloyd", n_init=50)</c> (волна 6, Н6). Эталон —
/// <c>Tools/MathGolden/export_kmeans_golden.py</c>. ГСЧ разные, поэтому сравнивается лучший из 100 запусков: тот же
/// минимум инерции и те же центры.
/// </summary>
public sealed class KMeansGoldenTests
{
    private static JsonElement Case(string name) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "kmeans.json"))).RootElement.GetProperty(name);

    [Theory]
    [InlineData("blobs4")]
    [InlineData("overlap5")]
    public void KMeans_BestOfRuns_MatchesSklearn(string name)
    {
        JsonElement golden = Case(name);
        int k = golden.GetProperty("k").GetInt32();
        Vector[] x = [.. golden.GetProperty("x").EnumerateArray().Select(r => new Vector([.. r.EnumerateArray().Select(v => v.GetDouble())]))];

        KMeans best = Enumerable.Range(1, 100)
            .Select(seed => { var m = new KMeans(k); m.Train(x, seed); return m; })
            .MinBy(m => m.Inertia)!;

        double expected = golden.GetProperty("inertia").GetDouble();
        Assert.Equal(expected, best.Inertia, expected * 1e-10);

        double[][] want = [.. golden.GetProperty("centers").EnumerateArray().Select(r => r.EnumerateArray().Select(v => v.GetDouble()).ToArray())];
        Vector[] got = [.. best.Centroids.OrderBy(c => c[0]).ThenBy(c => c[1])];
        for (int c = 0; c < k; c++)
        {
            Assert.Equal(want[c][0], got[c][0], 1e-9);
            Assert.Equal(want[c][1], got[c][1], 1e-9);
        }
    }

    /// <summary>Каждый запуск — неподвижная точка Ллойда: метки не меняются, центр — среднее своих точек.</summary>
    [Fact]
    public void KMeans_EveryRun_IsLloydFixedPoint()
    {
        JsonElement golden = Case("overlap5");
        int k = golden.GetProperty("k").GetInt32();
        Vector[] x = [.. golden.GetProperty("x").EnumerateArray().Select(r => new Vector([.. r.EnumerateArray().Select(v => v.GetDouble())]))];
        for (int seed = 1; seed <= 10; seed++)
        {
            var m = new KMeans(k);
            m.Train(x, seed);
            int[] labels = m.Classify(x);
            for (int c = 0; c < k; c++)
            {
                Vector[] members = [.. x.Where((_, i) => labels[i] == c)];
                Assert.NotEmpty(members);
                Assert.Equal(members.Average(v => v[0]), m.Centroids[c][0], 1e-9);
            }
        }
    }

    /// <summary>OnlineTuning сдвигает центр к точке: c + lr·(x − c) (прежде c + lr·x).</summary>
    [Fact]
    public void OnlineTuning_MovesCentroidTowardsPoint()
    {
        var m = new KMeans(2);
        m.Train([new Vector(0.0, 0.0), new Vector(0.0, 1.0), new Vector(10.0, 10.0), new Vector(10.0, 11.0)], 1);
        int c = m.Classify(new Vector(0.0, 0.0));
        Vector before = m.Centroids[c].Clone();
        m.OnlineTuning(new Vector(0.0, 0.0), 0.5);
        Assert.Equal(before[1] * 0.5, m.Centroids[c][1], 12);
    }
}
