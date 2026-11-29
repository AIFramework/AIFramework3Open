using AI.DataStructs.Algebraic;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Правило NaN как в numpy для минимума, максимума и суммы; края пустой выборки (В1).
/// </summary>
public sealed class NaNRuleExtremesTests
{
    private static readonly double[] s_withGap = [1.0, double.NaN, 2.0, 4.0];

    [Fact]
    public void MinMax_WithNaN_IsNaN_LikeNumpy()
    {
        // numpy.min / numpy.max: nan; numpy.nanmin / nanmax: 1 и 4
        Assert.True(double.IsNaN(new Vector(s_withGap).Min()));
        Assert.True(double.IsNaN(new Vector(s_withGap).Max()));
        Assert.True(double.IsNaN(Statistic.MaximalValue(new Vector(s_withGap))));
        Assert.True(double.IsNaN(Statistic.MinimalValue(new Vector(s_withGap))));

        Assert.Equal(1.0, new Vector(s_withGap).Min(skipNaN: true));
        Assert.Equal(4.0, new Vector(s_withGap).Max(skipNaN: true));

        using (NaNPolicy.Skip())
        {
            Assert.Equal(1.0, Statistic.MinimalValue(new Vector(s_withGap)));
            Assert.Equal(4.0, new Vector(s_withGap).Max());
        }
    }

    [Fact]
    public void MinMax_OfEmpty_IsAnError_AndOfAllNaNSkipped_IsNaN()
    {
        Assert.Throws<InvalidOperationException>(() => new Vector(0).Min());
        Assert.Throws<InvalidOperationException>(() => Statistic.MaximalValue(new Vector(0)));
        Assert.True(double.IsNaN(Statistic.Minimum([double.NaN, double.NaN], skipNaN: true)));
    }

    [Fact]
    public void Matrix_UsesTheSameRule()
    {
        var matrix = new Matrix(2, 2);
        matrix[0, 0] = 1; matrix[0, 1] = double.NaN; matrix[1, 0] = 3; matrix[1, 1] = -2;

        Assert.True(double.IsNaN(matrix.Sum()));
        Assert.True(double.IsNaN(matrix.Min()));
        Assert.Equal(2.0, matrix.Sum(skipNaN: true));

        using (NaNPolicy.Skip())
            Assert.Equal(-2.0, matrix.Min());
    }

    [Fact]
    public void Sum_OfEmpty_IsZero_MeanOfEmpty_IsNaN()
    {
        Assert.Equal(0.0, Statistic.Sum([]));
        Assert.Equal(0.0, new Matrix(0, 0).Sum());
        Assert.True(double.IsNaN(new Vector(0).Mean()));
        Assert.True(double.IsNaN(Statistic.CalcVariance([7.0])));
    }

    [Fact]
    public void HistogramCounts_ReportsSkippedNaN()
    {
        (double[] _, double[] counts) = Statistic.HistogramCounts([1.0, double.NaN, 2.0, double.NaN, 3.0], 3, out int skipped);

        Assert.Equal(2, skipped);
        Assert.Equal(3.0, counts.Sum());
    }
}
