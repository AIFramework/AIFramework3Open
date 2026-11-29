using AI.Simulation.DiscreteEvent;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Встроенные подсчёты дисперсии, переведённые на канон (№ 140): потоковый накопитель и сумма квадратов отклонений.
/// </summary>
public sealed class InlineVarianceCanonTests
{
    /// <summary>
    /// Стенд разведки sim-fuzzy-logic: десять значений offset + 0,1·k. Эталон — точный счёт в рациональных числах
    /// над теми же числами double (Python fractions). Прежний накопитель Σx² − (Σx)²/n давал 0,30298 / 0 / 15,08 / 120,68.
    /// </summary>
    [Theory]
    [InlineData(1e6, 1000000.45, 0.30276503541829375)]
    [InlineData(1e8, 100000000.45, 0.30276503650345843)]
    [InlineData(1e9, 1000000000.45, 0.30276502666007726)]
    [InlineData(1e10, 10000000000.45, 0.3027648954154687)]
    public void Tally_OnLargeOffset_MatchesExactArithmetic(double offset, double mean, double deviation)
    {
        var tally = new Tally();
        for (int k = 0; k < 10; k++) tally.Observe(offset + (0.1 * k));

        Assert.Equal(mean, tally.Mean, mean * 1e-15);
        Assert.Equal(deviation, tally.StandardDeviation, 1e-12);
    }

    [Fact]
    public void Tally_KeepsItsEdgeRules()
    {
        var tally = new Tally();

        Assert.Equal(0, tally.Mean);
        Assert.Equal(0, tally.StandardDeviation);

        tally.Observe(5);

        Assert.Equal(5, tally.Mean);
        Assert.Equal(0, tally.StandardDeviation);

        double[] xs = [2.5, 3.1, 4.7, 1.2, 9.9, 5.5, 0.3, 7.7];
        tally.Reset();
        foreach (double x in xs) tally.Observe(x);

        // numpy: mean 4.3625, std(ddof=1) 3.268436716754445
        Assert.Equal(4.3625, tally.Mean, 1e-14);
        Assert.Equal(3.268436716754445, tally.StandardDeviation, 1e-13);
        Assert.Equal(0.3, tally.Minimum);
        Assert.Equal(9.9, tally.Maximum);
    }

    [Fact]
    public void RunningMoments_AgreesWithTwoPassCanon()
    {
        var random = new Random(7);
        double[] data = [.. Enumerable.Range(0, 500).Select(_ => 1e7 + (random.NextDouble() * 3))];

        var running = new RunningMoments();
        foreach (double x in data) running.Add(x);

        var (mean, variance, count) = StatUtils.MeanAndVariance(data);

        Assert.Equal(count, running.Count);
        Assert.Equal(mean, running.Mean, 1e-8);
        Assert.Equal(variance, running.SampleVariance, variance * 1e-12);
        Assert.Equal(variance * (count - 1) / count, running.PopulationVariance, variance * 1e-12);
    }

    [Fact]
    public void RunningMoments_EdgesAreExplicit()
    {
        var running = new RunningMoments();

        Assert.True(double.IsNaN(running.Mean));
        Assert.True(double.IsNaN(running.SampleVariance));
        Assert.True(double.IsNaN(running.PopulationVariance));
        Assert.Equal(0, running.SumOfSquaredDeviations);

        running.Add(3);

        Assert.Equal(3, running.Mean);
        Assert.True(double.IsNaN(running.SampleVariance));
        Assert.Equal(0, running.PopulationVariance);

        running.Add(double.NaN);

        Assert.True(double.IsNaN(running.Mean));
    }

    [Fact]
    public void SumOfSquaredDeviations_IsVarianceTimesDegreesOfFreedom()
    {
        double[] data = [1e9 + 0.1, 1e9 + 0.4, 1e9 + 0.2, 1e9 + 0.9];

        Assert.Equal(Statistic.CalcVariance(data) * 3, Statistic.SumOfSquaredDeviations(data), 1e-12);
        Assert.Equal(0, Statistic.SumOfSquaredDeviations([]));
        Assert.Equal(0, Statistic.SumOfSquaredDeviations([42.0]));
    }
}
