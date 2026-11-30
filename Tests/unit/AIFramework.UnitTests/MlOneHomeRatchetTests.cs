using System.Text.RegularExpressions;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>Храповик классического ML (волна 6, Н6): поиск k ближайших и k-means++ — по одному дому.</summary>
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

    [GeneratedRegex(@"static\s+void\s+SiftDown\s*\(\s*int\[\]\s+heap")]
    private static partial Regex HeapSiftDown();

    [GeneratedRegex(@"NextDouble\(\)\s*\*\s*(total|distSum|sum)\b")]
    private static partial Regex KMeansPlusPlusSampling();
}
