using System;

namespace AI.Units;

/// <summary>
/// Децибелы — единственная запись 10·lg и 20·lg во фреймворке.
/// </summary>
/// <remarks>
/// По мощности: дБ = 10·lg(P₁/P₀); по амплитуде (напряжение, поле, давление): дБ = 20·lg(A₁/A₀).
/// дБм — мощность относительно 1 мВт. Прежде формулы были вписаны в строку около 45 раз
/// (Microwave, DSP, Physics, скрипт) и в двух помощниках AI.Microwave, один из которых — закрытая копия другого.
/// </remarks>
public static class Decibels
{
    /// <summary>Отношение мощностей в децибелы: 10·lg r.</summary>
    /// <param name="ratio">Отношение мощностей</param>
    public static double FromPowerRatio(double ratio) => 10.0 * Math.Log10(ratio);

    /// <summary>Децибелы в отношение мощностей: 10^(дБ/10).</summary>
    /// <param name="db">Децибелы</param>
    public static double ToPowerRatio(double db) => Math.Pow(10.0, db / 10.0);

    /// <summary>Отношение амплитуд в децибелы: 20·lg r.</summary>
    /// <param name="ratio">Отношение амплитуд</param>
    public static double FromAmplitudeRatio(double ratio) => 20.0 * Math.Log10(ratio);

    /// <summary>Децибелы в отношение амплитуд: 10^(дБ/20).</summary>
    /// <param name="db">Децибелы</param>
    public static double ToAmplitudeRatio(double db) => Math.Pow(10.0, db / 20.0);

    /// <summary>Мощность в ваттах в дБм: 10·lg(P / 1 мВт).</summary>
    /// <param name="watts">Мощность, Вт</param>
    public static double WattsToDbm(double watts) => FromPowerRatio(watts * 1000.0);

    /// <summary>дБм в ватты: 10^(дБм/10) мВт.</summary>
    /// <param name="dbm">Мощность, дБм</param>
    public static double DbmToWatts(double dbm) => ToPowerRatio(dbm) / 1000.0;
}
