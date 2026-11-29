using AI;
using AI.Distances;
using AI.HighLevelFunctions;
using AI.Statistics;
using AI.Units;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Помощники ядра этапа 1: одна реализация каждого понятия, сверка со scipy и стандартной библиотекой Python.
/// </summary>
public class CoreHelpersTests
{
    [Fact]
    public void ScalarMinimizer_MatchesScipyFminbound()
    {
        // scipy.optimize.fminbound(lambda x: (x-2)**2 + sin(5x), 0, 4) = 2.184352858290028
        ScalarMinimum m = ScalarMinimizer.Minimize(x => ((x - 2) * (x - 2)) + Math.Sin(5 * x), 0, 4);

        Assert.True(m.Converged);
        Assert.Equal(2.184352858290028, m.X, 9);

        ScalarMinimum peak = ScalarMinimizer.Maximize(x => -((x - 1) * (x - 1)), -3, 3);
        Assert.Equal(1, peak.X, 5);
        Assert.Equal(0, peak.Value, 9);

        Assert.Throws<ArgumentException>(() => ScalarMinimizer.Minimize(x => x, 1, 1));
    }

    [Fact]
    public void AnglesAndDecibels_FollowDefinitions()
    {
        Assert.Equal(Math.PI, Angles.ToRadians(180), 15);
        Assert.Equal(57.29577951308232, Angles.ToDegrees(1), 12);

        Assert.Equal(20, Decibels.FromPowerRatio(100), 12);
        Assert.Equal(40, Decibels.FromAmplitudeRatio(100), 12);
        Assert.Equal(100, Decibels.ToPowerRatio(20), 10);
        Assert.Equal(100, Decibels.ToAmplitudeRatio(40), 10);
        Assert.Equal(30, Decibels.WattsToDbm(1), 12);
        Assert.Equal(1, Decibels.DbmToWatts(30), 12);
    }

    [Theory]
    [InlineData(180, 180)]
    [InlineData(-180, 180)]
    [InlineData(540, 180)]
    [InlineData(-190, 170)]
    [InlineData(10, 10)]
    public void WrapDegrees180_IsHalfOpenOnTheLeft(double angle, double expected)
    {
        // Канон (−180; 180]: прежде Wrap180(180) давал −180
        Assert.Equal(expected, CircularStatistics.WrapDegrees180(angle), 12);
    }

    [Fact]
    public void WrapDegrees_TinyNegativeIsZero()
    {
        // Прежде Normalize(−1e-20) давал 360
        Assert.Equal(0, CircularStatistics.WrapDegrees(-1e-20));
        Assert.Equal(359, CircularStatistics.WrapDegrees(-1), 12);
    }

    [Fact]
    public void Require_RejectsNaNAndOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Require.Positive(double.NaN, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Require.Positive(0, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Require.Finite(double.PositiveInfinity, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Require.Probability(1.5, "p"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Require.InRange(5, 0, 4, "x"));
        Assert.Throws<ArgumentException>(() => Require.NotEmpty(Array.Empty<int>(), "items"));

        Require.Positive(1e-300, "x");
        Require.NonNegative(0, "x");
        Require.Probability(1, "p");
    }

    [Fact]
    public void SoftmaxAndLogistic_AreStableOnExtremeArguments()
    {
        // scipy.special.softmax([1000, 1001, 999]) и log_softmax
        double[] p = StatUtils.Softmax([1000.0, 1001, 999]);
        Assert.Equal(0.24472847, p[0], 7);
        Assert.Equal(0.66524096, p[1], 7);
        Assert.Equal(1, p.Sum(), 14);

        var log = new double[3];
        StatUtils.LogSoftmaxValues([1000.0, 1001, 999], log);
        Assert.Equal(-1.40760596, log[0], 7);

        // Малая температура — большие логиты: прежде у ClassifierWithLLM все экспоненты обнулялись
        double[] sharp = StatUtils.Softmax([-3.0, -1, -2], inverseTemperature: 1000);
        Assert.Equal(1, sharp[1], 12);

        Assert.Equal(0, StatUtils.Logistic(-800));
        Assert.Equal(0.9525741268224334, StatUtils.Logistic(3), 15);
    }

    [Fact]
    public void Entropy_MatchesScipy()
    {
        // scipy.stats.entropy([1, 2, 3], base=2) и entropy([0.2, 0.3, 0.5])
        Assert.Equal(1.459147917027245, Statistic.Entropy([1.0, 2, 3], logBase: 2), 14);
        Assert.Equal(1.0296530140645737, Statistic.Entropy([0.2, 0.3, 0.5]), 14);
        Assert.Equal(0, Statistic.Entropy([0.0, 5]));
        Assert.True(double.IsNaN(Statistic.Entropy([])));
        Assert.Throws<ArgumentOutOfRangeException>(() => Statistic.Entropy([1.0, -1]));
    }

    [Fact]
    public void GcdAndJaccard_HaveOneRule()
    {
        Assert.Equal(6, IntegerMath.Gcd(-12, 18));
        Assert.Equal(0, IntegerMath.Gcd(0L, 0L));

        var empty = new HashSet<int>();
        Assert.Equal(0, BaseDist.JaccardCoef(empty, new HashSet<int>()));   // было NaN
        Assert.Equal(1, BaseDist.JaccardCoef<int>(empty, new HashSet<int>(), bothEmpty: 1));
        Assert.Equal(0.5, BaseDist.JaccardCoef(new HashSet<int> { 1, 2 }, new HashSet<int> { 2, 3, 1, 4 }), 15);
    }
}
