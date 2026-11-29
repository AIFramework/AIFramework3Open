using System.Text.Json;
using AI.DataStructs.Algebraic;
using AI.Statistics;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Канон МНК: одно разложение на несколько откликов, гребень в стандартизованных единицах, выбор силы гребня по GCV.
/// </summary>
public class LeastSquaresSystemsTests
{
    private static readonly Lazy<JsonElement> s_gcv = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Golden", "ridge_gcv.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    });

    [Theory]
    [InlineData(CovarianceKind.Classical)]
    [InlineData(CovarianceKind.Hc1)]
    [InlineData(CovarianceKind.NeweyWest)]
    public void FitMany_IsBitIdentical_ToSeparateFits(CovarianceKind kind)
    {
        var rng = new Random(11);
        int n = 60, k = 4;
        var design = new Matrix(n, k);
        var responses = new Vector[3];
        for (int r = 0; r < responses.Length; r++) responses[r] = new Vector(n);

        for (int i = 0; i < n; i++)
        {
            design[i, 0] = 1;
            for (int j = 1; j < k; j++) design[i, j] = rng.NextDouble() + (1e8 * (j == 1 ? 1 : 0));
            for (int r = 0; r < responses.Length; r++) responses[r][i] = (r + 1) * design[i, 2] - design[i, 3] + rng.NextDouble();
        }

        var options = new LeastSquaresOptions { Covariance = kind, Lags = 2 };
        IReadOnlyList<LeastSquaresFit> many = OrdinaryLeastSquares.FitMany(design, responses, options);

        for (int r = 0; r < responses.Length; r++)
        {
            LeastSquaresFit single = OrdinaryLeastSquares.Fit(design, responses[r], options);

            Assert.Equal(single.Coefficients.ToArray(), many[r].Coefficients.ToArray());
            Assert.Equal(single.StandardErrors.ToArray(), many[r].StandardErrors.ToArray());
            Assert.Equal(single.Residuals.ToArray(), many[r].Residuals.ToArray());
            Assert.Equal(single.ResidualSumOfSquares, many[r].ResidualSumOfSquares);
            Assert.Equal(single.FStatistic, many[r].FStatistic);
        }
    }

    [Fact]
    public void StandardizedRidge_DoesNotDependOnRegressorScale()
    {
        var rng = new Random(12);
        int n = 50;
        var small = new Matrix(n, 3);
        var large = new Matrix(n, 3);
        var y = new Vector(n);
        for (int i = 0; i < n; i++)
        {
            double a = rng.NextDouble(), b = a + (0.1 * rng.NextDouble());
            small[i, 0] = large[i, 0] = 1;
            small[i, 1] = a; large[i, 1] = a;
            small[i, 2] = b; large[i, 2] = 1000 * b;
            y[i] = a + b + (0.2 * rng.NextDouble());
        }

        var options = new LeastSquaresOptions { Ridge = 5, StandardizedRidge = true };
        LeastSquaresFit fitSmall = OrdinaryLeastSquares.Fit(small, y, options);
        LeastSquaresFit fitLarge = OrdinaryLeastSquares.Fit(large, y, options);

        for (int i = 0; i < n; i++) Assert.Equal(fitSmall.Fitted[i], fitLarge.Fitted[i], 1e-10);
        Assert.Equal(fitSmall.Coefficients[2], 1000 * fitLarge.Coefficients[2], 1e-9);

        // Без стандартизации тот же штраф даёт разные модели
        LeastSquaresFit rawSmall = OrdinaryLeastSquares.Fit(small, y, new LeastSquaresOptions { Ridge = 5 });
        LeastSquaresFit rawLarge = OrdinaryLeastSquares.Fit(large, y, new LeastSquaresOptions { Ridge = 5 });
        Assert.True(Math.Abs(rawSmall.Fitted[0] - rawLarge.Fitted[0]) > 1e-6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SelectRidge_MatchesGcvByDefinition(bool standardized)
    {
        JsonElement golden = s_gcv.Value;
        double[][] rows = [.. golden.GetProperty("x").EnumerateArray().Select(r => r.EnumerateArray().Select(v => v.GetDouble()).ToArray())];
        var design = new Matrix(rows.Length, 4);
        for (int i = 0; i < rows.Length; i++)
        {
            design[i, 0] = 1;
            for (int j = 0; j < 3; j++) design[i, j + 1] = rows[i][j];
        }

        var y = new Vector([.. golden.GetProperty("y").EnumerateArray().Select(v => v.GetDouble())]);
        JsonElement item = golden.GetProperty("cases").EnumerateArray().First(c => c.GetProperty("standardized").GetBoolean() == standardized);
        double[] grid = [.. item.GetProperty("grid").EnumerateArray().Select(v => v.GetDouble())];
        double[] scores = [.. item.GetProperty("scores").EnumerateArray().Select(v => v.GetDouble())];
        double[] dfs = [.. item.GetProperty("dfs").EnumerateArray().Select(v => v.GetDouble())];
        var options = new LeastSquaresOptions { StandardizedRidge = standardized };

        for (int g = 0; g < grid.Length; g += 4)
        {
            RidgeSelection single = OrdinaryLeastSquares.SelectRidge(design, y, options, [grid[g]]);
            Assert.Equal(scores[g], single.Score, 1e-9 * scores[g]);
            Assert.Equal(dfs[g], single.EffectiveParameters, 1e-9);
        }

        RidgeSelection best = OrdinaryLeastSquares.SelectRidge(design, y, options, grid);
        Assert.Equal(item.GetProperty("best_ridge").GetDouble(), best.Ridge);
        Assert.Equal(item.GetProperty("best_score").GetDouble(), best.Score, 1e-9 * best.Score);
    }
}
