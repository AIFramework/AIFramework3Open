using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AI.Extensions;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Перемешивание и разбиение выборки (волна 6, № 49, 50): один канон в ядре, сверка с sklearn.
/// </summary>
/// <remarks>
/// Без перемешивания алгоритм sklearn задаёт номера целиком — они сверяются точно (Golden/data_split.json из
/// Tools/MathGolden/export_data_split_golden.py). С перемешиванием генератор numpy другой, поэтому проверяются свойства:
/// разбиение — это разбиение, размеры частей как у sklearn, доли классов в блоках сохраняются.
/// </remarks>
public sealed class DataSplitGoldenTests
{
    private static readonly JsonElement Golden =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "data_split.json"))).RootElement;

    private static int[] Ints(JsonElement g, string name) => [.. g.GetProperty(name).EnumerateArray().Select(v => v.GetInt32())];

    /// <summary>Генератор с заранее заданными ответами: проверяет порядок обменов и аргументы <c>Next</c>.</summary>
    private sealed class ScriptedRandom(params int[] answers) : Random
    {
        private int _next;

        public System.Collections.Generic.List<int> Bounds { get; } = [];

        public override int Next(int maxValue)
        {
            Bounds.Add(maxValue);
            return answers[_next++];
        }
    }

    /// <summary>
    /// Проход сверху вниз, как <c>numpy.random.shuffle</c>: для i = n − 1 … 1 обмен i со случайным j ∈ [0, i].
    /// Ответы 0, 0, 0 дают на [0, 1, 2, 3] перестановку [1, 2, 3, 0] и запрашивают Next(4), Next(3), Next(2); прежний
    /// проход снизу вверх запрашивал Next(1), Next(2), Next(3), Next(4).
    /// </summary>
    [Fact]
    public void Shuffle_GoesTopDown_LikeNumpy()
    {
        var random = new ScriptedRandom(0, 0, 0);
        int[] data = [0, 1, 2, 3];

        data.Shuffle(random);

        Assert.Equal([1, 2, 3, 0], data);
        Assert.Equal([4, 3, 2], random.Bounds);
    }

    /// <summary>Старые перегрузки с зерном, массив и список — одна и та же перестановка.</summary>
    [Fact]
    public void ShuffleOverloads_AgreeForSameSeed()
    {
        int[] expected = new Random(3).Permutation(9);
        int[] array = [.. Enumerable.Range(0, 9)];
        var list = Enumerable.Range(0, 9).ToList();
        System.Collections.Generic.IList<int> readOnlyWrapper = new System.Collections.ObjectModel.Collection<int>([.. Enumerable.Range(0, 9)]);

        array.Shuffle(seed: 3);
        list.Shuffle(new Random(3));
        readOnlyWrapper.Shuffle(new Random(3));

        Assert.Equal(expected, array);
        Assert.Equal(expected, list);
        Assert.Equal(expected, readOnlyWrapper);
    }

    [Fact]
    public void TrainTest_WithoutShuffle_MatchesSklearn()
    {
        foreach (JsonElement c in Golden.GetProperty("train_test").EnumerateArray())
        {
            (int[] train, int[] test) = DataSplit.TrainTest(c.GetProperty("n").GetInt32(), c.GetProperty("test").GetDouble(), random: null);

            Assert.Equal(Ints(c, "train_idx"), train);
            Assert.Equal(Ints(c, "test_idx"), test);
        }
    }

    /// <summary>С перемешиванием: размеры как у sklearn (⌈доля · n⌉ тестовых), части не пересекаются и покрывают всё.</summary>
    [Fact]
    public void TrainTest_WithShuffle_IsPartitionOfSklearnSizes()
    {
        foreach (JsonElement c in Golden.GetProperty("train_test").EnumerateArray())
        {
            int n = c.GetProperty("n").GetInt32();
            (int[] train, int[] test) = DataSplit.TrainTest(n, c.GetProperty("test").GetDouble(), new Random(1));

            Assert.Equal(Ints(c, "test_idx").Length, test.Length);
            Assert.Equal(Enumerable.Range(0, n), train.Concat(test).Order());
        }

        (int[] a, _) = DataSplit.TrainTest(30, 0.2, new Random(5));
        (int[] b, _) = DataSplit.TrainTest(30, 0.2, new Random(5));
        Assert.Equal(a, b);
    }

    [Fact]
    public void KFold_WithoutShuffle_MatchesSklearn()
    {
        foreach (JsonElement c in Golden.GetProperty("kfold").EnumerateArray())
        {
            int[] assignment = DataSplit.KFold(c.GetProperty("n").GetInt32(), c.GetProperty("k").GetInt32(), random: null);

            Assert.Equal(Ints(c, "assignment"), assignment);
        }
    }

    /// <summary>С перемешиванием размеры блоков те же, что без него.</summary>
    [Fact]
    public void KFold_WithShuffle_KeepsFoldSizes()
    {
        foreach (JsonElement c in Golden.GetProperty("kfold").EnumerateArray())
        {
            int n = c.GetProperty("n").GetInt32(), k = c.GetProperty("k").GetInt32();
            int[] shuffled = DataSplit.KFold(n, k, new Random(2));

            Assert.Equal(Sizes(Ints(c, "assignment"), k), Sizes(shuffled, k));
        }
    }

    [Fact]
    public void StratifiedKFold_WithoutShuffle_MatchesSklearn()
    {
        foreach (JsonElement c in Golden.GetProperty("stratified").EnumerateArray())
        {
            int[] assignment = DataSplit.StratifiedKFold(Ints(c, "labels"), c.GetProperty("k").GetInt32(), random: null);

            Assert.Equal(Ints(c, "assignment"), assignment);
        }
    }

    /// <summary>С перемешиванием каждый блок получает столько же объектов каждого класса, сколько без него.</summary>
    [Fact]
    public void StratifiedKFold_WithShuffle_KeepsClassAllocation()
    {
        foreach (JsonElement c in Golden.GetProperty("stratified").EnumerateArray())
        {
            int[] labels = Ints(c, "labels");
            int k = c.GetProperty("k").GetInt32();
            int[] shuffled = DataSplit.StratifiedKFold(labels, k, new Random(4));

            foreach (int label in labels.Distinct())
            {
                int[] members = [.. Enumerable.Range(0, labels.Length).Where(i => labels[i] == label)];

                Assert.Equal(Sizes([.. members.Select(i => Ints(c, "assignment")[i])], k), Sizes([.. members.Select(i => shuffled[i])], k));
            }
        }
    }

    [Fact]
    public void Fold_ReturnsSortedComplementaryIndices()
    {
        (int[] train, int[] test) = DataSplit.Fold([1, 0, 1, 2, 0], 1);

        Assert.Equal([1, 3, 4], train);
        Assert.Equal([0, 2], test);
    }

    [Fact]
    public void ImpossibleFolds_AreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DataSplit.KFold(3, 4, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => DataSplit.KFold(3, 1, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => DataSplit.StratifiedKFold([0, 0, 1, 1], 3, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => DataSplit.TrainTest(5, 1.5, null));
    }

    private static int[] Sizes(int[] assignment, int folds)
    {
        var sizes = new int[folds];

        foreach (int fold in assignment) sizes[fold]++;

        return sizes;
    }
}
