using AI.Earth.Astronomy;
using AI.Earth.Geodesy;
using AI.Earth.Spatial;
using AI.Units;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>Срочные ошибки AI.Earth (разведка domain-duplicates §5.1 З1, З2 и Д18).</summary>
public sealed class EarthUrgentFixesTests
{
    /// <summary>З1: каждая секунда суток переживает JulianDate → ToDateTime (было 704 ошибки ровно на 60 с).</summary>
    [Fact]
    public void JulianDate_RoundTrip_KeepsEverySecondOfTheDay()
    {
        var day = new DateTime(2024, 6, 21, 0, 0, 0, DateTimeKind.Utc);
        int errors = 0;

        for (int second = 0; second < 86_400; second++)
        {
            DateTime moment = day.AddSeconds(second);
            if (AstronomicalTime.ToDateTime(AstronomicalTime.JulianDate(moment)) != moment) errors++;
        }

        Assert.Equal(0, errors);
    }

    /// <summary>Д18: до 1582 года — тот же пролептический григорианский календарь (было 1500-03-01 → 1500-02-20).</summary>
    [Fact]
    public void JulianDate_BeforeGregorianReform_IsProlepticGregorian()
    {
        var moment = new DateTime(1500, 3, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(moment, AstronomicalTime.ToDateTime(AstronomicalTime.JulianDate(moment)));
        Assert.Equal(2451545.0, AstronomicalTime.JulianDate(new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)));
    }

    /// <summary>
    /// З2 и Д18: Unspecified — это UTC, Local переводится; часовой угол одного момента не зависит от вида DateTime
    /// (было: высота Солнца 44,12° вместо 57,68° на машине UTC+3; JD 2 460 482,875 вместо 2 460 483,0).
    /// </summary>
    [Fact]
    public void DateTimeKind_DoesNotChangeTheMoment()
    {
        var utc = new DateTime(2024, 6, 21, 9, 30, 0, DateTimeKind.Utc);

        Assert.Equal(2460483.0, AstronomicalTime.JulianDate(new DateTime(2024, 6, 21, 12, 0, 0)));
        Assert.Equal(SolarPosition.HourAngle(utc, 37.62), SolarPosition.HourAngle(utc.ToLocalTime(), 37.62), 1e-9);
        Assert.Equal(SolarPosition.HourAngle(utc, 37.62), SolarPosition.HourAngle(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified), 37.62), 1e-9);

        double angle = SolarPosition.HourAngle(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), -179);
        Assert.InRange(angle, -180, 180);
    }

    /// <summary>GeoBounds.Around: три дефекта рамки стенда — у каждого WithinRadius давал 0 точек вместо 1.</summary>
    [Theory]
    [InlineData(89.5, 0, 89.5, 180, 150_000)]          // круг накрывает полюс
    [InlineData(0, 0, 8.99, 0, 1_000_000)]             // северный край: градус по той же сфере, что и расстояние
    [InlineData(60, 0, 67, 42.5, 2_196_290)]           // касательный меридиан на высокой широте
    public void WithinRadius_FindsPointsAtTheEdgeOfTheCircle(double lat, double lon, double pointLat, double pointLon, double radius)
    {
        var index = new GeoIndex<int>();
        index.Add(new GeoPoint(pointLat, pointLon), 1);

        var found = index.WithinRadius(new GeoPoint(lat, lon), new Quantity(radius, Dimension.LengthDim));

        Assert.Single(found);
    }
}
