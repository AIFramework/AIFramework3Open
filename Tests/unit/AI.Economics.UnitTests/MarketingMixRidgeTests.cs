using AI.DataStructs.Algebraic;
using AI.Economics.Marketing;
using Xunit;

namespace AI.Economics.UnitTests;

/// <summary>
/// Гребень MMM: штраф в стандартизованных единицах, сила по умолчанию — обобщённая перекрёстная проверка.
/// </summary>
public class MarketingMixRidgeTests
{
    private static MmmInput Input(double scale, double webSpread = 10000, double webLift = 250_000)
    {
        var rng = new Random(20261130);
        int n = 104;
        var tv = new Vector(n);
        var web = new Vector(n);
        var sales = new Vector(n);
        double carryTv = 0, carryWeb = 0;

        for (int t = 0; t < n; t++)
        {
            tv[t] = scale * (rng.NextDouble() < 0.6 ? 50000 + (30000 * rng.NextDouble()) : 0);
            web[t] = scale * (20000 + (webSpread * rng.NextDouble()));
            carryTv = tv[t] + (0.6 * carryTv);
            carryWeb = web[t] + (0.2 * carryWeb);
            double tvEffect = carryTv / (carryTv + (scale * 60000)), webEffect = carryWeb / (carryWeb + (scale * 25000));
            sales[t] = scale * (1_000_000 + (400_000 * tvEffect) + (webLift * webEffect)
                + (80_000 * Math.Sin(2 * Math.PI * t / 52)) + (30_000 * (rng.NextDouble() - 0.5)));
        }

        return new MmmInput
        {
            Sales = sales,
            Channels = [new MediaChannel { Name = "ТВ", Spend = tv }, new MediaChannel { Name = "Интернет", Spend = web }],
            TuningIterations = 600,
        };
    }

    [Fact]
    public void DefaultRidge_IsChosenByGcv_AndReported()
    {
        MmmResult result = MarketingMixModel.Fit(Input(1));

        Assert.True(result.Ridge > 0);
        Assert.InRange(result.MediaShare, 0.1, 0.4);
    }

    [Fact]
    public void Result_DoesNotDependOnDataScale()
    {
        MmmResult unit = MarketingMixModel.Fit(Input(1) with { Ridge = 1 });
        MmmResult thousandth = MarketingMixModel.Fit(Input(0.001) with { Ridge = 1 });

        Assert.Equal(unit.MediaShare, thousandth.MediaShare, 1e-6);
        Assert.Equal(unit.RSquared, thousandth.RSquared, 1e-9);
    }

    [Fact]
    public void NegativeRidge_IsRejected() =>
        Assert.Throws<ArgumentException>(() => MarketingMixModel.Fit(Input(1) with { Ridge = -1 }));

    [Fact]
    public void ChannelWithoutEffect_IsWarnedByTStatistic()
    {
        // Решение владельца по В3: |t| < 2, то есть относительная ошибка вклада больше 50 % (ковариация канона МНК)
        MmmResult result = MarketingMixModel.Fit(Input(1, webLift: 0));

        ChannelEffect web = result.Channels.Single(c => c.Name == "Интернет");
        Assert.True(web.ContributionRelativeError > 0.5, $"ошибка вклада интернета {web.ContributionRelativeError}");
        Assert.True(result.Channels.Single(c => c.Name == "ТВ").ContributionRelativeError < 0.5);

        string warning = Assert.Single(result.Warnings, w => w.Contains("«Интернет»"));
        Assert.Contains("|t|", warning);
        Assert.DoesNotContain(result.Warnings, w => w.Contains("«ТВ»"));
        Assert.Contains(result.Interpret().Warnings, w => w.Contains("«Интернет»"));
    }

    [Fact]
    public void NearlyConstantChannel_IsWarnedWithCause()
    {
        // Затраты интернета с разбросом 2,5 %: |t| около 3 (коэффициент держится на разгоне адстока), а вклад —
        // в десятки раз больше всех продаж. Предупреждение называет причину — почти постоянные затраты.
        MmmResult result = MarketingMixModel.Fit(Input(1, webSpread: 500));

        string warning = Assert.Single(result.Warnings, w => w.Contains("«Интернет»"));
        Assert.Contains("почти постоянны", warning);
        Assert.DoesNotContain(result.Warnings, w => w.Contains("«ТВ»"));
    }
}
