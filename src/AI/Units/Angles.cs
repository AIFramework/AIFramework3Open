using System;

namespace AI.Units;

/// <summary>
/// Перевод углов между градусами и радианами — единственная запись множителя π/180 во фреймворке.
/// </summary>
/// <remarks>
/// Прежде множитель был вписан в строку около 80 раз в восьми сборках, а в AI.Earth было три своих
/// константы градуса. Совпадает с <c>math.radians</c> и <c>math.degrees</c> Python.
/// </remarks>
public static class Angles
{
    /// <summary>Радиан в одном градусе: π/180.</summary>
    public const double RadiansPerDegree = Math.PI / 180.0;

    /// <summary>Градусов в одном радиане: 180/π.</summary>
    public const double DegreesPerRadian = 180.0 / Math.PI;

    /// <summary>Градусы в радианы.</summary>
    /// <param name="degrees">Угол, градусы</param>
    public static double ToRadians(double degrees) => degrees * RadiansPerDegree;

    /// <summary>Радианы в градусы.</summary>
    /// <param name="radians">Угол, радианы</param>
    public static double ToDegrees(double radians) => radians * DegreesPerRadian;
}
