using AI.DataStructs.Algebraic;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Правило NaN в описательной статистике: по умолчанию NaN попадает в результат (как numpy), пропуск — явно.
/// </summary>
public class NaNPolicyTests
{
    private static readonly double[] s_withGap = [1.0, double.NaN, 2.0, 4.0];
    private static readonly double[] s_clean = [1.0, 2.0, 4.0];

    [Fact]
    public void Default_PropagatesNaN_LikeNumpy()
    {
        var v = new Vector(s_withGap);

        Assert.True(double.IsNaN(v.Mean()));
        Assert.True(double.IsNaN(v.Std()));
        Assert.True(double.IsNaN(v.Dispersion()));
        Assert.True(double.IsNaN(Statistic.Skewness(s_withGap)));
        Assert.True(double.IsNaN(Statistic.Pearson(s_withGap, [1.0, 2.0, 3.0, 4.0])));
        Assert.True(double.IsNaN(Statistic.Cov(s_withGap, [1.0, 2.0, 3.0, 4.0])));
        Assert.All(Statistic.ZScores(s_withGap), z => Assert.True(double.IsNaN(z)));
        Assert.True(double.IsNaN(new Matrix(new double[,] { { 1, double.NaN } }).Mean()));
    }

    [Fact]
    public void ExplicitParameter_SkipsNaN()
    {
        (double mean, double variance, int count) = StatUtils.MeanAndVariance(s_withGap, skipNaN: true);

        Assert.Equal(7.0 / 3, mean, 1e-15);
        Assert.Equal(Statistic.CalcVariance(s_clean), variance, 1e-15);
        Assert.Equal(3, count);
        Assert.Equal(7.0 / 3, Statistic.ExpectedValue(new Vector(s_withGap), skipNaN: true), 1e-15);
    }

    [Fact]
    public void Scope_SkipsNaN_OnlyInsideBlock()
    {
        var v = new Vector(s_withGap);

        using (NaNPolicy.Skip())
        {
            Assert.True(NaNPolicy.SkipsNaN);
            Assert.Equal(7.0 / 3, v.Mean(), 1e-15);
            Assert.Equal(new Vector(s_clean).Std(), v.Std(), 1e-15);
            Assert.Equal(Statistic.Pearson(s_clean, [1.0, 3.0, 4.0]), Statistic.Pearson(s_withGap, [1.0, 2.0, 3.0, 4.0]), 1e-15);

            // Явный параметр сильнее области
            Assert.True(double.IsNaN(StatUtils.MeanAndVariance(s_withGap, skipNaN: false).mean));
        }

        Assert.False(NaNPolicy.SkipsNaN);
        Assert.True(double.IsNaN(v.Mean()));
    }

    [Fact]
    public void Scope_DoesNotLeakToOtherThreads()
    {
        using var ready = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        double outside = 0;

        var other = new Thread(() =>
        {
            ready.Wait();
            outside = new Vector(s_withGap).Mean();
            done.Set();
        });
        other.Start();

        using (NaNPolicy.Skip())
        {
            ready.Set();
            done.Wait();
            Assert.Equal(7.0 / 3, new Vector(s_withGap).Mean(), 1e-15);
        }

        other.Join();
        Assert.True(double.IsNaN(outside));
    }

    [Fact]
    public void Imputation_SkipsNaN_ByMeaning()
    {
        Vector filled = new Vector(s_withGap).NanToMean();

        Assert.Equal(7.0 / 3, filled[1], 1e-15);
    }
}
