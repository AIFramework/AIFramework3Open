#nullable enable
using System;
using AI.Geometry.Primitives;

namespace AI.Geometry.Transforms;

/// <summary>
/// Сферические координаты единичного вектора — единственный дом во фреймворке (Microwave, Earth).
/// </summary>
/// <remarks>
/// Два соглашения, оба в радианах, различаются именем функции:
/// <list type="bullet">
/// <item>физическое (ISO 80000-2, TR 38.901): зенит θ от оси +Z, 0 — вверх, π/2 — плоскость XY;</item>
/// <item>географическое: широта (угол места) от плоскости XY, +π/2 — ось +Z.</item>
/// </list>
/// Азимут (долгота) φ в обоих — от оси +X против часовой стрелки, в (−π; π]. Зенит и широта дополняют друг друга до
/// π/2. Углы по вектору считаются через atan2 по обеим координатам, а не arccos/arcsin одной компоненты: так нет потери
/// точности у полюсов и не нужен зажим в [−1; 1].
/// </remarks>
public static class SphericalCoordinates
{
    /// <summary>Единичный вектор по зениту θ (от +Z) и азимуту φ (от +X против часовой стрелки), радианы</summary>
    /// <param name="zenith">Зенитный угол, радианы.</param>
    /// <param name="azimuth">Азимут, радианы.</param>
    public static Vector3 FromZenithAzimuth(double zenith, double azimuth)
    {
        double sinZenith = Math.Sin(zenith);
        return new Vector3(sinZenith * Math.Cos(azimuth), sinZenith * Math.Sin(azimuth), Math.Cos(zenith));
    }

    /// <summary>Единичный вектор по широте (от плоскости XY к +Z) и долготе (от +X против часовой стрелки), радианы</summary>
    /// <param name="latitude">Широта, радианы.</param>
    /// <param name="longitude">Долгота, радианы.</param>
    public static Vector3 FromLatitudeLongitude(double latitude, double longitude)
    {
        double cosLatitude = Math.Cos(latitude);
        return new Vector3(cosLatitude * Math.Cos(longitude), cosLatitude * Math.Sin(longitude), Math.Sin(latitude));
    }

    /// <summary>Зенит θ ∈ [0; π] и азимут φ ∈ (−π; π] направления вектора (длина не важна), радианы</summary>
    /// <param name="direction">Ненулевой вектор.</param>
    public static (double Zenith, double Azimuth) ZenithAzimuth(Vector3 direction)
        => (Math.Atan2(Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y)), direction.Z), Math.Atan2(direction.Y, direction.X));

    /// <summary>Широта ∈ [−π/2; π/2] и долгота ∈ (−π; π] направления вектора (длина не важна), радианы</summary>
    /// <param name="direction">Ненулевой вектор.</param>
    public static (double Latitude, double Longitude) LatitudeLongitude(Vector3 direction)
        => (Math.Atan2(direction.Z, Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y))), Math.Atan2(direction.Y, direction.X));

    /// <summary>Орты θ̂ (рост зенита) и φ̂ (рост азимута) в направлении вектора</summary>
    /// <param name="direction">Ненулевой вектор.</param>
    /// <remarks>На оси Z азимут не определён; берётся φ = atan2(y, x) = 0, как у <see cref="ZenithAzimuth"/>.</remarks>
    public static (Vector3 Theta, Vector3 Phi) ZenithAzimuthBasis(Vector3 direction)
    {
        var (zenith, azimuth) = ZenithAzimuth(direction);
        double cosZenith = Math.Cos(zenith), sinZenith = Math.Sin(zenith);
        double cosAzimuth = Math.Cos(azimuth), sinAzimuth = Math.Sin(azimuth);
        return (
            new Vector3(cosZenith * cosAzimuth, cosZenith * sinAzimuth, -sinZenith),
            new Vector3(-sinAzimuth, cosAzimuth, 0));
    }
}
