using AI.Statistics;

namespace AI.Earth.Astronomy;

/// <summary>
/// Астрономические шкалы времени: юлианская дата и звёздное время.
/// </summary>
/// <remarks>
/// <para>
/// Гражданский календарь непригоден для расчётов: месяцы разной длины, високосные годы,
/// смена стиля в 1582 году. Юлианская дата — непрерывный счёт суток от одной эпохи,
/// и разность двух дат в ней есть просто число суток.
/// </para>
/// <para>
/// Разница между шкалами UT1 и UTC (до 0.9 секунды) и поправка на динамическое время здесь
/// не учитываются: для расчёта положения Солнца с точностью до минуты это несущественно,
/// для точной астрометрии — существенно.
/// </para>
/// </remarks>
public static class AstronomicalTime
{
    /// <summary>Юлианская дата эпохи J2000.0 — полдень 1 января 2000 года</summary>
    public const double J2000 = 2451545.0;

    /// <summary>Юлианская дата полуночи 1 января 1 года (пролептический григорианский календарь) — начало отсчёта DateTime</summary>
    private const double JulianDateOfDateTimeZero = 1721425.5;

    /// <summary>
    /// Момент в шкале UTC: <see cref="DateTimeKind.Unspecified"/> считается UTC, <see cref="DateTimeKind.Local"/>
    /// переводится из пояса машины. Одно правило для всех расчётов сборки.
    /// </summary>
    /// <remarks>
    /// Прежде <c>Unspecified</c> переводился как местное время (результат зависел от пояса машины), а часовой угол брал
    /// время суток момента как есть: момент вида <c>Local</c> на машине UTC+3 давал высоту Солнца 44,12° вместо 57,68°.
    /// </remarks>
    internal static DateTime AsUtc(DateTime moment) => moment.Kind switch
    {
        DateTimeKind.Utc => moment,
        DateTimeKind.Local => moment.ToUniversalTime(),
        _ => DateTime.SpecifyKind(moment, DateTimeKind.Utc),
    };

    /// <summary>Юлианская дата момента времени</summary>
    /// <param name="moment">Момент в шкале UTC (<see cref="DateTimeKind.Unspecified"/> считается UTC)</param>
    /// <remarks>
    /// Календарь — пролептический григорианский, как у <see cref="DateTime"/>: даты до 1582 года тоже григорианские.
    /// Счёт идёт по тикам, без разложения на год, месяц и день.
    /// </remarks>
    public static double JulianDate(DateTime moment)
    {
        long ticks = AsUtc(moment).Ticks;
        long days = ticks / TimeSpan.TicksPerDay;

        return JulianDateOfDateTimeZero + days + ((double)(ticks - (days * TimeSpan.TicksPerDay)) / TimeSpan.TicksPerDay);
    }

    /// <summary>Модифицированная юлианская дата: отсчёт от полуночи 17 ноября 1858 года</summary>
    /// <param name="moment">Момент в шкале UTC</param>
    public static double ModifiedJulianDate(DateTime moment) => JulianDate(moment) - 2400000.5;

    /// <summary>Момент времени по юлианской дате (UTC, пролептический григорианский календарь)</summary>
    /// <param name="julianDate">Юлианская дата</param>
    /// <remarks>
    /// Результат округляется до миллисекунды — точности юлианской даты в double (около 50 мкс). Прежде секунды
    /// округлялись отдельно, 60 превращалось в 0 без переноса в минуты, и 704 момента суток из 86 400 возвращались на
    /// минуту раньше (00:01:00 → 00:00:00); до 1582 года действовал юлианский календарь, а в <see cref="JulianDate"/> —
    /// григорианский.
    /// </remarks>
    public static DateTime ToDateTime(double julianDate)
    {
        double days = julianDate - JulianDateOfDateTimeZero;
        double whole = Math.Floor(days);
        long milliseconds = (long)Math.Round((days - whole) * 86_400_000.0);

        return new DateTime((long)whole * TimeSpan.TicksPerDay, DateTimeKind.Utc)
            .AddTicks(milliseconds * TimeSpan.TicksPerMillisecond);
    }

    /// <summary>Число юлианских столетий от эпохи J2000.0</summary>
    /// <param name="moment">Момент в шкале UTC</param>
    public static double CenturiesSinceJ2000(DateTime moment) => (JulianDate(moment) - J2000) / 36525.0;

    /// <summary>
    /// Гринвичское среднее звёздное время в градусах
    /// </summary>
    /// <param name="moment">Момент в шкале UTC</param>
    /// <remarks>
    /// Звёздные сутки короче солнечных примерно на четыре минуты: за сутки Земля успевает
    /// сместиться по орбите, и чтобы Солнце вновь оказалось на юге, ей нужно довернуться.
    /// </remarks>
    public static double GreenwichSiderealTime(DateTime moment)
    {
        double julian = JulianDate(moment);
        double t = (julian - J2000) / 36525.0;

        double degrees = 280.46061837
            + (360.98564736629 * (julian - J2000))
            + (0.000387933 * t * t)
            - (t * t * t / 38710000.0);

        return CircularStatistics.WrapDegrees(degrees);
    }

    /// <summary>Местное звёздное время в градусах</summary>
    /// <param name="moment">Момент в шкале UTC</param>
    /// <param name="longitude">Долгота в градусах, положительная к востоку</param>
    public static double LocalSiderealTime(DateTime moment, double longitude)
    {
        double local = GreenwichSiderealTime(moment) + longitude;

        return CircularStatistics.WrapDegrees(local);
    }

    /// <summary>Номер дня в году</summary>
    /// <param name="moment">Дата</param>
    public static int DayOfYear(DateTime moment) => moment.DayOfYear;
}
