using AI.DataStructs.Algebraic;
using AI.Econometrics;
using AI.Economics.Forecasting;
using Xunit;

namespace AI.Economics.UnitTests;

/// <summary>
/// Честность результатов (вторая волна, этап 4): неопределённые ошибки и пропущенные точки видны вызывающему.
/// </summary>
public class HonestResultsTests
{
    [Theory]
    [InlineData(LimitedDependentModel.Probit)]
    [InlineData(LimitedDependentModel.Poisson)]
    public void LimitedDependent_SingularInformation_IsReportedInWarnings(LimitedDependentModel model)
    {
        // Два одинаковых регрессора: информационная матрица вырождена при любых коэффициентах
        var rng = new Random(5);
        int n = 120;
        var x = new Matrix(n, 2);
        var y = new Vector(n);
        for (int i = 0; i < n; i++)
        {
            double value = rng.NextDouble() * 2 - 1;
            x[i, 0] = value;
            x[i, 1] = value;
            y[i] = model == LimitedDependentModel.Probit ? (value + (0.5 * (rng.NextDouble() - 0.5)) > 0 ? 1 : 0) : rng.Next(0, 4);
        }

        LimitedDependentResult result = LimitedDependent.Fit(x, y, model);

        Assert.Contains(result.Warnings, w => w.Contains("Информационная матрица необратима"));
        Assert.All(result.Coefficients, c => Assert.True(double.IsNaN(c.StandardError)));
        Assert.Contains(result.Interpret().Warnings, w => w.Contains("Информационная матрица необратима"));
    }

    [Fact]
    public void LimitedDependent_RegularData_HasNoEstimationWarnings()
    {
        var rng = new Random(6);
        int n = 200;
        var x = new Matrix(n, 1);
        var y = new Vector(n);
        for (int i = 0; i < n; i++)
        {
            x[i, 0] = rng.NextDouble() * 2 - 1;
            y[i] = Math.Max(0, 0.3 + x[i, 0] + (rng.NextDouble() - 0.5));
        }

        LimitedDependentResult tobit = LimitedDependent.Fit(x, y, LimitedDependentModel.Tobit);

        Assert.True(tobit.Converged);
        Assert.Empty(tobit.Warnings);
    }

    [Fact]
    public void SMape_CountsSkippedZeroPoints()
    {
        var actual = new Vector([0.0, 0.0, 10.0, 0.0, 5.0]);
        var forecast = new Vector([0.0, 0.0, 8.0, 1.0, 5.0]);

        double value = ForecastMetrics.SMape(actual, forecast, out int skipped);

        Assert.Equal(2, skipped);
        Assert.Equal(((2.0 / 9) + 2.0 + 0) / 3, value, 1e-15);
        Assert.Equal(value, ForecastMetrics.SMape(actual, forecast));
    }

    [Fact]
    public void SMape_AllZero_IsNaN_WithAllPointsSkipped()
    {
        var zeros = new Vector(4);

        Assert.True(double.IsNaN(ForecastMetrics.SMape(zeros, zeros, out int skipped)));
        Assert.Equal(4, skipped);
    }
}
