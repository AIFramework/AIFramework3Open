using AI.Biology.Genetics;
using AI.Simulation.DiscreteEvent;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Срочные ошибки предметных сборок (разведка domain-duplicates §5.1): эталоны стендов domain\harness.
/// </summary>
public sealed class DomainUrgentFixesTests
{
    /// <summary>Л4: 5 событий, предел 2, продолжение — выполняются все пять (было 1, 2, 4, 5).</summary>
    [Fact]
    public void RunToCompletion_WithLimit_ThenContinue_RunsEveryEvent()
    {
        var engine = new SimulationEngine(1);
        var done = new List<int>();
        for (int k = 1; k <= 5; k++)
        {
            int id = k;
            engine.Schedule(k, () => done.Add(id));
        }

        engine.RunToCompletion(2);
        Assert.Equal([1, 2], done);

        engine.RunToCompletion();
        Assert.Equal([1, 2, 3, 4, 5], done);
    }

    /// <summary>
    /// Б1: SequenceEvolution теперь берёт канон RandomEngine.NextPoisson. Прежний алгоритм Кнута при λ &gt; 745
    /// давал в среднем 744,3 события при λ = 800, 1000 и 5000.
    /// </summary>
    [Theory]
    [InlineData(800.0)]
    [InlineData(1000.0)]
    [InlineData(5000.0)]
    public void Poisson_OfLargeMean_HasThatMean(double lambda)
    {
        var random = new Random(3);
        double sum = 0;
        const int draws = 4000;
        for (int i = 0; i < draws; i++) sum += RandomEngine.NextPoisson(random, lambda);

        // Стандартная ошибка среднего √(λ/4000): 0,45 … 1,1; допуск — 5 ошибок
        Assert.InRange(sum / draws, lambda - (5 * Math.Sqrt(lambda / draws)), lambda + (5 * Math.Sqrt(lambda / draws)));
    }

    /// <summary>Б3: особи в классе с нулевой ожидаемой долей — отказ, а не «согласуется» (было χ² 0,556, p 0,757).</summary>
    [Fact]
    public void Mendel_ObservationsInImpossibleClass_AreRejectedExplicitly()
    {
        Assert.Throws<ArgumentException>(() => Mendel.TestRatio([70, 25, 5], [0.75, 0.25, 0.0]));

        // Класс с нулевой долей и без наблюдений в критерий не входит; χ² как у scipy.stats.chisquare([70, 30], [75, 25])
        (double chi, double p, bool fits) = Mendel.TestRatio([70, 30, 0], [0.75, 0.25, 0.0]);
        Assert.Equal(4.0 / 3.0, chi, 1e-12);
        Assert.Equal(0.24821307898992373, p, 1e-9);
        Assert.True(fits);
    }
}
