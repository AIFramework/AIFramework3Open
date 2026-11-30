using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.KNN;
using AI.ML.Classification;
using AI.ML.Clustering;
using AI.ML.Utils.MetricsTools;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Остаток Н6 против sklearn (эталон <c>Tools/MathGolden/export_ml_classic_golden.py</c>): гауссов наивный Байес,
/// логистический классификатор, kNN; SOM — по свойствам карты (эталона в окружении нет).
/// </summary>
public sealed class ClassicMlGoldenTests
{
    private static readonly JsonElement Golden =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "ml_classic.json"))).RootElement;

    private static Vector[] Rows(JsonElement g, string name) =>
        [.. g.GetProperty(name).EnumerateArray().Select(r => new Vector([.. r.EnumerateArray().Select(v => v.GetDouble())]))];

    private static int[] Ints(JsonElement g, string name) => [.. g.GetProperty(name).EnumerateArray().Select(v => v.GetInt32())];

    /// <summary>
    /// GaussianNB: апостериор до 1e-9. На 300 признаках прежний код (произведение плотностей) уходил в равномерное
    /// распределение 0,5/0,5; лог-апостериор ядра даёт то же, что sklearn.
    /// </summary>
    [Theory]
    [InlineData("nb")]
    [InlineData("nb_wide")]
    public void Bayes_MatchesGaussianNB(string name)
    {
        JsonElement g = Golden.GetProperty(name);
        var model = new BayesianClassifier();
        model.Train(Rows(g, "x"), Ints(g, "y"));

        Vector[] probe = Rows(g, "probe"), proba = Rows(g, "proba");
        for (int i = 0; i < probe.Length; i++)
        {
            Vector p = model.ClassifyProbVector(probe[i]);
            for (int c = 0; c < p.Count; c++)
                Assert.Equal(proba[i][c], p[c], 1e-9);
        }
    }

    /// <summary>LinearClassifierBinarry = LogisticRegression(C): коэффициенты до 1e-6, вероятности до 1e-8.</summary>
    [Theory]
    [InlineData("1.0", 1.0)]
    [InlineData("0.1", 0.1)]
    public void LinearClassifier_MatchesLogisticRegression(string key, double c)
    {
        JsonElement g = Golden.GetProperty("logit");
        JsonElement want = g.GetProperty("C" + key);
        var model = new LinearClassifierBinarry(3) { C = c };
        Vector[] x = Rows(g, "x");
        model.Train(x, Ints(g, "y"));

        Assert.Equal(want.GetProperty("intercept").GetDouble(), model.Coefficients[0], 1e-6);
        double[] coef = [.. want.GetProperty("coef").EnumerateArray().Select(v => v.GetDouble())];
        for (int j = 0; j < coef.Length; j++)
            Assert.Equal(coef[j], model.Coefficients[j + 1], 1e-6);

        double[] proba = [.. want.GetProperty("proba").EnumerateArray().Select(v => v.GetDouble())];
        for (int i = 0; i < proba.Length; i++)
            Assert.Equal(proba[i], model.Probability(x[i]), 1e-8);
    }

    /// <summary>KNNCl(K = 5) = KNeighborsClassifier(5, brute): метки и доли голосов.</summary>
    [Fact]
    public void Knn_MatchesKNeighborsClassifier()
    {
        JsonElement g = Golden.GetProperty("knn");
        var model = new KNNCl { K = 5 };
        model.Train(Rows(g, "x"), Ints(g, "y"));

        Vector[] probe = Rows(g, "probe"), proba = Rows(g, "proba");
        int[] predict = Ints(g, "predict");
        for (int i = 0; i < probe.Length; i++)
        {
            Assert.Equal(predict[i], model.Classify(probe[i]));
            Vector p = model.ClassifyProbVector(probe[i]);
            for (int c = 0; c < p.Count; c++)
                Assert.Equal(proba[i][c], p[c], 1e-12);
        }
    }

    /// <summary>Канон top-k: по возрастанию, при равенстве — меньший номер.</summary>
    [Fact]
    public void TopK_IsSortedAndStable()
    {
        double[] d = [5, 1, 3, 1, 0, 3];
        Assert.Equal([4, 1, 3], NearestNeighbors.TopK(d, 3));
        Assert.Equal([4, 1, 3, 2, 5, 0], NearestNeighbors.TopK(d, 10));
        Assert.Empty(NearestNeighbors.TopK(d, 0));
    }

    /// <summary>
    /// SOM на точках отрезка [0, 1]: соседние нейроны цепочки — соседние участки (веса монотонны), карта покрывает
    /// данные (ошибка квантования мала). Онлайновый k-средних такого порядка не даёт.
    /// </summary>
    [Fact]
    public void Som_PreservesTopologyOnLine()
    {
        var rng = new Random(3);
        Vector[] data = [.. Enumerable.Range(0, 400).Select(_ => new Vector(rng.NextDouble(), 0.0))];
        var som = new KohonenNet(10, 2, seed: 7) { Steps = 30 };
        som.Train(data, 0);

        double[] w = [.. som.Centroids.Select(c => c[0])];
        bool increasing = w.Zip(w.Skip(1)).All(p => p.First < p.Second);
        bool decreasing = w.Zip(w.Skip(1)).All(p => p.First > p.Second);
        Assert.True(increasing || decreasing, "веса цепочки не упорядочены: " + string.Join(", ", w.Select(v => v.ToString("F3"))));

        double quantization = data.Average(x => som.Centroids.Min(c => Math.Abs(c[0] - x[0])));
        Assert.True(quantization < 0.05, $"ошибка квантования {quantization}");
    }
}
