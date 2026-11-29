using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Статистика рядов в ядре (Д6): АКФ, скользящее и экспоненциальное среднее — сверка со statsmodels и pandas.
/// </summary>
public class TimeSeriesCanonTests
{
    private static readonly double[] Series = [1, 3, 2, 5, 4, 6, 8, 7, 9, 12];

    [Fact]
    public void Autocorrelation_MatchesStatsmodelsAcf()
    {
        // statsmodels.tsa.stattools.acf(x, nlags=3, adjusted=False)
        double[] acf = Statistic.Autocorrelation(Series, 3);

        Assert.Equal(1.0, acf[0], 15);
        Assert.Equal(0.5255523535062441, acf[1], 14);
        Assert.Equal(0.3613832853025937, acf[2], 14);
        Assert.Equal(0.1770413064361192, acf[3], 14);
        Assert.Equal(acf[2], Statistic.AutocorrelationAt(Series, 2), 15);
    }

    [Fact]
    public void Autocorrelation_OfConstantSeries_IsNaN()
    {
        // 0/0, как в statsmodels; прежде TrajectoryAnalysis давала нули, ARIMA — NaN
        Assert.All(Statistic.Autocorrelation([5.0, 5, 5, 5], 2), r => Assert.True(double.IsNaN(r)));
        Assert.True(double.IsNaN(Statistic.AutocorrelationAt([1.0, 2, 3], 3)));
    }

    [Fact]
    public void MovingAverage_MatchesPandasRolling()
    {
        // pandas Series.rolling(3).mean().dropna()
        double[] expected = [2, 10.0 / 3, 11.0 / 3, 5, 6, 7, 8, 28.0 / 3];
        double[] ma = Statistic.MovingAverage(Series, 3);

        Assert.Equal(expected.Length, ma.Length);
        for (int i = 0; i < ma.Length; i++)
            Assert.Equal(expected[i], ma[i], 13);

        Assert.Empty(Statistic.MovingAverage(Series, 11));
        Assert.Throws<ArgumentOutOfRangeException>(() => Statistic.MovingAverage(Series, 0));
    }

    [Fact]
    public void ExponentialMovingAverage_MatchesPandasEwm()
    {
        // pandas Series.ewm(alpha=0.3, adjust=False).mean()
        double[] expected = [1, 1.6, 1.72, 2.704, 3.0928, 3.96496, 5.175472, 5.7228304, 6.70598128, 8.2941869];
        double[] ema = Statistic.ExponentialMovingAverage(Series, 0.3);

        for (int i = 0; i < ema.Length; i++)
            Assert.Equal(expected[i], ema[i], 7);

        Assert.Throws<ArgumentOutOfRangeException>(() => Statistic.ExponentialMovingAverage(Series, 0));
    }
}
