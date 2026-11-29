using AI.DataStructs.Algebraic;
using AI.Fuzzy;
using AI.ML.Classification;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Операции над степенями принадлежности — одна реализация каждой пары; классификатор выдаёт вероятности.
/// </summary>
public class FuzzyNormsTests
{
    [Theory]
    [InlineData(0.3, 0.8)]
    [InlineData(0.0, 1.0)]
    [InlineData(0.55, 0.55)]
    public void Norms_MatchTheirDefinitions(double a, double b)
    {
        Assert.Equal(Math.Min(a, b), FuzzyNorms.And(a, b), 15);
        Assert.Equal(Math.Max(a, b), FuzzyNorms.Or(a, b), 15);
        Assert.Equal(a * b, FuzzyNorms.And(a, b, FuzzyNorm.Product), 15);
        Assert.Equal(a + b - a * b, FuzzyNorms.Or(a, b, FuzzyNorm.Product), 15);

        // Ягер, w = 2: формулы прежнего FuzzySetGenerator
        Assert.Equal(1 - Math.Min(1, Math.Sqrt((1 - a) * (1 - a) + (1 - b) * (1 - b))), FuzzyNorms.And(a, b, FuzzyNorm.Yager, 2), 15);
        Assert.Equal(Math.Min(1, Math.Sqrt(a * a + b * b)), FuzzyNorms.Or(a, b, FuzzyNorm.Yager, 2), 15);

        // При большом w Ягер стремится к Заде
        Assert.Equal(Math.Min(a, b), FuzzyNorms.And(a, b, FuzzyNorm.Yager, 400), 2);
    }

    [Fact]
    public void FlvOperators_AreZadeh_OtherPairsAreExplicit()
    {
        FLV a = new FLV(0.3), b = new FLV(0.8);

        Assert.Equal(0.3, (double)(a & b), 15);   // было 0,24 (произведение)
        Assert.Equal(0.8, (double)(a | b), 15);   // было 0,86 (вероятностная сумма)
        Assert.Equal(0.24, (double)FLV.And(a, b, FuzzyNorm.Product), 15);
        Assert.Equal(0.86, (double)FLV.Or(a, b, FuzzyNorm.Product), 15);
        Assert.Throws<ArgumentOutOfRangeException>(() => FuzzyNorms.And(0.1, 0.2, FuzzyNorm.Yager, 0));
    }

    [Fact]
    public void FuzzyClassifier_GivesProbabilitiesThatSumToOne()
    {
        // Пример разведки: 6 точек двух классов, вход (0,25; −3) — прежде «вероятности» 4,072 и −3,072
        var features = new[]
        {
            new Vector(0.0, -3.0), new Vector(0.5, -2.5), new Vector(0.2, -3.5),
            new Vector(3.0, 2.0), new Vector(2.5, 3.0), new Vector(3.5, 2.5),
        };
        var classes = new[] { 0, 0, 0, 1, 1, 1 };

        var classifier = new FuzzyClassifier();
        classifier.Train(features, classes);

        foreach (Vector x in features.Append(new Vector(0.25, -3.0)))
        {
            Vector p = classifier.ClassifyProbVector(x);
            Assert.All(p, v => Assert.InRange(v, 0.0, 1.0));
            Assert.Equal(1.0, p.Sum(), 12);
        }
    }
}
