using System.Text.RegularExpressions;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>Храповик классического ML (волна 6, Н6): поиск k ближайших, k-means++, перемешивание и разбиение — по одному дому.</summary>
public sealed partial class MathOneHomeRatchetTests
{
    /// <summary>Куча отбора k наименьших: было 2 (KNNCl, KnnHeap), стало 1 — NearestNeighbors.TopK.</summary>
    [Fact]
    public void NearestNeighborHeap_IsWrittenOnce() =>
        AssertRatchet("отбор k ближайших — AI.ML.Utils.MetricsTools.NearestNeighbors.TopK", HeapSiftDown(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.ML/Utils/MetricsTools/NearestNeighbors.cs"] = 1 });

    /// <summary>
    /// Взвешенный случайный выбор «рулеткой» (k-means++ D², Гиллеспи, ALNS): дом — RandomItemSelection.GetIndex; k-means++
    /// на нём (было 2 копии в k-средних). Остаток: AI.Algorithms без ссылки на ядро (ALNS) и метод Гиллеспи Chem —
    /// не в задаче волны.
    /// </summary>
    [Fact]
    public void WeightedRandomChoice_HasOneHome() =>
        AssertRatchet("взвешенный выбор — AI.Statistics.RandomItemSelection.GetIndex", KMeansPlusPlusSampling(),
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["src/AI/Statistics/RandomItemSelection.cs"] = 1,
                ["src/AI.Algorithms/VRP/ALNS.cs"] = 1,
                ["src/AI.Solvers.Chem/Kinetics/StochasticKinetics.cs"] = 1,
            });

    /// <summary>
    /// Перемешивание Фишера — Йетса (№ 49): было 15 копий в двух направлениях, стало одно — ShuffleExtensions (сверху
    /// вниз). Остаток — AI.Algorithms (LaCAM*, генетический и табу-поиск VRP): у проекта нет ссылки на ядро.
    /// </summary>
    [Fact]
    public void FisherYatesShuffle_HasOneHome() =>
        AssertRatchet("перемешивание — AI.Extensions.ShuffleExtensions", FisherYatesStep(),
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["src/AI/Extensions/ShuffleExtensions.cs"] = 1,
                ["src/AI.Algorithms/MAPF/LaCAMStar.cs"] = 1,
                ["src/AI.Algorithms/VRP/GeneticVRP.cs"] = 1,
                ["src/AI.Algorithms/VRP/TabuSearchVRP.cs"] = 1,
            });

    /// <summary>
    /// Обходы канона перемешивания: System.Random.Shuffle (другая формула — другая перестановка при том же зерне) и
    /// сортировка по случайному ключу. Было 4 (Кохонен, Tr38901, два в CausalForest), стало 0.
    /// </summary>
    [Fact]
    public void RandomOrderShortcuts_AreNotUsed() =>
        AssertRatchet("перемешивание — AI.Extensions.ShuffleExtensions", RandomOrderShortcut(), new Dictionary<string, int>());

    /// <summary>
    /// Разбиение выборки (№ 50): train/test «монеткой» по объекту было в двух конвейерах, блоки k-fold по остатку
    /// <c>% folds</c> — в банкротстве и QSAR. Стало: AI.Statistics.DataSplit (две строки с <c>% folds</c> — размеры
    /// блоков KFold и раздача StratifiedKFold).
    /// </summary>
    [Fact]
    public void DataSplit_HasOneHome()
    {
        AssertRatchet("train/test — AI.Statistics.DataSplit.TrainTest", CoinFlipSplit(), new Dictionary<string, int>());
        AssertRatchet("k-fold — AI.Statistics.DataSplit", FoldByRemainder(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI/Statistics/DataSplit.cs"] = 2 });
    }

    /// <summary>
    /// OpenBLAS — необязательный ускоритель через OpRegistry (Н8): было 27 прямых вызовов CpuBlas в MatMul, Conv2d и
    /// ConvTranspose2d, стало одно — регистрация в OpRegistry; типы OpenBlasSharp видит только CpuBlas.
    /// </summary>
    [Fact]
    public void OpenBlas_IsReachedOnlyThroughOpRegistry()
    {
        AssertRatchet("ускоритель умножения — OpRegistry.TryGetSgemm", DirectCpuBlasCall(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.NeuralNetworks/V2/Ops/OpRegistry.cs"] = 1 });
        AssertRatchet("OpenBlasSharp — только в CpuBlas", OpenBlasSharpUsing(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.NeuralNetworks/V2/Ops/CpuBlas.cs"] = 1 });
    }

    /// <summary>
    /// Штраф L1/L2 (реестр № 75): было 3 копии субградиента, у двух ошибка знака (константа l1 вместо l1·sign(w)),
    /// и ручной спуск эластичной сети; стало одно — ElasticNet.PenaltySubgradient (вектор и число) и координатный
    /// спуск ElasticNet.Fit (как sklearn).
    /// </summary>
    [Fact]
    public void L1Penalty_HasOneHome() =>
        AssertRatchet("реестр № 75: штраф L1 — AI.Statistics.ElasticNet.PenaltySubgradient / ElasticNet.Fit", L1PenaltyTerm(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI/Statistics/ElasticNet.cs"] = 2 });

    /// <summary>
    /// Ручной спуск с проекцией на симплекс (реестр № 75): последняя копия — SyntheticControl — переведена на
    /// QpSolver (веса доноров — задача квадратичного программирования); до неё так же ушли MeanVariance, CVaR, PriceOptimizer.
    /// </summary>
    [Fact]
    public void SimplexProjection_HasNoCopies() =>
        AssertRatchet("реестр № 75: проекция на симплекс — задача для AI.Solvers.Optimization.QpSolver (Σw = 1, w ≥ 0)", SimplexProjection(),
            new Dictionary<string, int>(StringComparer.Ordinal));

    /// <summary>
    /// Граница смещения слоя 1/√fan_in (реестр № 76): было 3 ручных подсчёта fan_in (Linear, Conv2d, ConvTranspose2d),
    /// стало правило Init.BiasUniform_ с fan_in из Init.CalcFanInOut.
    /// </summary>
    [Fact]
    public void BiasFanIn_HasOneHome() =>
        AssertRatchet("реестр № 76: смещение U(−1/√fan_in, 1/√fan_in) — Init.BiasUniform_ (fan_in — Init.CalcFanInOut)", BiasBoundFromFanIn(),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["src/AI.NeuralNetworks/V2/Nn/Init.cs"] = 1 });

    [GeneratedRegex(@"\bProject(To|Onto)Simplex\b|\(\s*cumulative\s*-\s*1\s*\)\s*/")]
    private static partial Regex SimplexProjection();

    [GeneratedRegex(@"1f\s*/\s*MathF\.Sqrt\(\s*(fanIn|inFeatures|fan_in)\s*\)")]
    private static partial Regex BiasBoundFromFanIn();

    [GeneratedRegex(@"\bl1\s*\*\s*Math\.Sign\b|\bl1\s*\*\s*\w+\.Transform\(\s*\w+\s*=>\s*Math\.Sign|\+\s*l1\s*\+")]
    private static partial Regex L1PenaltyTerm();

    [GeneratedRegex(@"\bCpuBlas\.")]
    private static partial Regex DirectCpuBlasCall();

    [GeneratedRegex(@"using\s+OpenBlasSharp\b")]
    private static partial Regex OpenBlasSharpUsing();

    [GeneratedRegex(@"\.Next\(\s*\w+\s*\+\s*1\s*\)")]
    private static partial Regex FisherYatesStep();

    [GeneratedRegex(@"\b(_?rng|_?rnd|_?random|Random\.Shared|context\.Random)\.Shuffle\s*\(|OrderBy\(\s*\w+\s*=>\s*\w+\.Next(Double)?\(\)\s*\)")]
    private static partial Regex RandomOrderShortcut();

    [GeneratedRegex(@"NextDouble\(\)\s*<=?\s*\w*(train|Train)\w*")]
    private static partial Regex CoinFlipSplit();

    [GeneratedRegex(@"%\s*folds\b")]
    private static partial Regex FoldByRemainder();

    [GeneratedRegex(@"static\s+void\s+SiftDown\s*\(\s*int\[\]\s+heap")]
    private static partial Regex HeapSiftDown();

    [GeneratedRegex(@"NextDouble\(\)\s*\*\s*(total|distSum|sum)\b")]
    private static partial Regex KMeansPlusPlusSampling();
}
