using AI.DataStructs.Algebraic;
using AI.Econometrics;
using AI.Economics.Forecasting;
using AI.Statistics;
using Xunit;
using ArimaOrder = AI.Econometrics.ArimaOrder;
using SeasonalityType = AI.Econometrics.SeasonalityType;

namespace AI.Economics.UnitTests;

/// <summary>
/// ARIMA и экспоненциальное сглаживание живут в AI.Econometrics (Д5); фасады Economics собирают из результата канона
/// прогноз с толкованием, не считая сами. Прежние имена порядка и сезонности — адаптеры без логики.
/// </summary>
public sealed class ForecastModelsCanonTests
{
    private static Vector Ar1(int n, double phi, int seed)
    {
        var rng = new Random(seed);
        var y = new Vector(n);
        double previous = 0;
        for (int t = 0; t < n; t++)
        {
            previous = (phi * previous) + RandomEngine.NextGaussian(rng, 0, 1);
            y[t] = 50 + previous;
        }

        return y;
    }

    [Fact]
    public void ArimaModel_RecoversAr1_AndFacadeRepeatsItExactly()
    {
        Vector y = Ar1(300, 0.7, 11);
        var order = new ArimaOrder { P = 1 };

        ForecastEstimate canon = new ArimaModel().Fit(y, order, 6);
        ForecastResult facade = new Arima().Fit(y, order, 6);

        Assert.InRange(canon.Parameters["ar1"], 0.6, 0.8);
        Assert.Equal(canon.PointForecast.ToArray(), facade.PointForecast.ToArray());
        Assert.Equal(canon.Aic, facade.Aic);
        Assert.Equal("ARIMA(1,0,0)", canon.Model);
    }

    [Fact]
    public void LegacyArimaOrder_ConvertsImplicitly()
    {
#pragma warning disable CS0618 // проверяется адаптер прежнего имени
        var legacy = new AI.Economics.Forecasting.ArimaOrder { P = 1, D = 1, Q = 2, SeasonalP = 1, Season = 12 };
        ArimaOrder order = legacy;
        Assert.Equal("SARIMAX(1,1,2)(1,0,0)[12]", legacy.ToString());
#pragma warning restore CS0618

        Assert.Equal(new ArimaOrder { P = 1, D = 1, Q = 2, SeasonalP = 1, Season = 12 }, order);
        Assert.Equal(4, order.ParameterCount);
    }

    [Fact]
    public void ExponentialSmoothingModel_FacadeRepeatsItExactly()
    {
        var y = new Vector(96);
        for (int t = 0; t < 96; t++) y[t] = 100 + t + (10 * Math.Sin(2 * Math.PI * t / 12));

        ForecastEstimate canon = new ExponentialSmoothingModel().Fit(y, 12, 12, SeasonalityType.Additive);
        ForecastResult facade = new ExponentialSmoothing().Fit(y, 12, 12, SeasonalityType.Additive);

        Assert.Equal(canon.PointForecast.ToArray(), facade.PointForecast.ToArray());
        Assert.Equal(canon.Model, facade.Model);
        Assert.Equal(ExponentialSmoothingModel.AutoFit(y, 12, 12).Aic, ExponentialSmoothing.AutoFit(y, 12, 12).Aic);
    }
}
