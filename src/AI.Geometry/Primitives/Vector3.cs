using System;
using System.Globalization;
using AI.Units;
using Vector = AI.DataStructs.Algebraic.Vector;

namespace AI.Geometry.Primitives;

/// <summary>
/// Точка или вектор в трёхмерном пространстве
/// </summary>
/// <param name="X">Координата X</param>
/// <param name="Y">Координата Y</param>
/// <param name="Z">Координата Z</param>
/// <remarks>
/// Значимый тип, а не <see cref="Vector"/>: точек бывают десятки тысяч на кадр
/// траектории или на элементарную ячейку, и размещать под каждую список в куче
/// слишком дорого. Для алгоритмов, принимающих <see cref="Vector"/>, есть
/// <see cref="ToVector"/> и <see cref="FromVector"/>.
/// </remarks>
public readonly record struct Vector3(double X, double Y, double Z)
{
    /// <summary>Нулевой вектор</summary>
    public static Vector3 Zero => new(0, 0, 0);

    /// <summary>Сумма</summary>
    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    /// <summary>Разность</summary>
    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    /// <summary>Смена знака</summary>
    public static Vector3 operator -(Vector3 a) => new(-a.X, -a.Y, -a.Z);

    /// <summary>Умножение на число</summary>
    public static Vector3 operator *(Vector3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);

    /// <summary>Умножение на число</summary>
    public static Vector3 operator *(double k, Vector3 a) => a * k;

    /// <summary>Деление на число</summary>
    public static Vector3 operator /(Vector3 a, double k) => new(a.X / k, a.Y / k, a.Z / k);

    /// <summary>Скалярное произведение</summary>
    public double Dot(Vector3 other) => (X * other.X) + (Y * other.Y) + (Z * other.Z);

    /// <summary>Векторное произведение</summary>
    public Vector3 Cross(Vector3 other) => new(
        (Y * other.Z) - (Z * other.Y),
        (Z * other.X) - (X * other.Z),
        (X * other.Y) - (Y * other.X));

    /// <summary>Длина вектора</summary>
    public double Length => Math.Sqrt(Dot(this));

    /// <summary>Квадрат длины</summary>
    public double LengthSquared => Dot(this);

    /// <summary>Единичный вектор того же направления</summary>
    public Vector3 Normalized
    {
        get
        {
            double length = Length;
            return length > 0 ? this / length : Zero;
        }
    }

    /// <summary>Расстояние до другой точки</summary>
    public double DistanceTo(Vector3 other) => (this - other).Length;

    /// <summary>Угол с другим вектором, градусы</summary>
    public double AngleTo(Vector3 other)
    {
        double lengths = Length * other.Length;

        if (lengths <= 0)
            return double.NaN;

        return Math.Acos(Math.Clamp(Dot(other) / lengths, -1, 1)) * Angles.DegreesPerRadian;
    }

    /// <summary>Покомпонентное произведение</summary>
    public Vector3 Scale(Vector3 other) => new(X * other.X, Y * other.Y, Z * other.Z);

    /// <summary>Покомпонентный минимум</summary>
    /// <param name="a">Первый вектор</param>
    /// <param name="b">Второй вектор</param>
    public static Vector3 Min(Vector3 a, Vector3 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));

    /// <summary>Покомпонентный максимум</summary>
    /// <param name="a">Первый вектор</param>
    /// <param name="b">Второй вектор</param>
    public static Vector3 Max(Vector3 a, Vector3 b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

    /// <summary>Покомпонентный модуль</summary>
    /// <param name="a">Вектор</param>
    public static Vector3 Abs(Vector3 a) => new(Math.Abs(a.X), Math.Abs(a.Y), Math.Abs(a.Z));

    /// <summary>Линейная интерполяция a + (b − a)·t</summary>
    /// <param name="a">Значение при t = 0</param>
    /// <param name="b">Значение при t = 1</param>
    /// <param name="t">Параметр; вне отрезка [0, 1] дает экстраполяцию</param>
    public static Vector3 Lerp(Vector3 a, Vector3 b, double t) => a + ((b - a) * t);

    /// <summary>Координата по индексу</summary>
    public double this[int index] => index switch
    {
        0 => X,
        1 => Y,
        2 => Z,
        _ => throw new ArgumentOutOfRangeException(nameof(index), "У точки три координаты")
    };

    /// <summary>Представление вектором фреймворка</summary>
    public Vector ToVector() => new(X, Y, Z);

    /// <summary>Создаёт точку из вектора фреймворка</summary>
    /// <param name="vector">Вектор длины 3</param>
    public static Vector3 FromVector(Vector vector)
    {
        ArgumentNullException.ThrowIfNull(vector);

        if (vector.Count != 3)
            throw new ArgumentException("Ожидается вектор длины 3", nameof(vector));

        return new Vector3(vector[0], vector[1], vector[2]);
    }

    /// <summary>Координаты через пробел</summary>
    public override string ToString()
        => string.Format(CultureInfo.InvariantCulture, "{0:F6} {1:F6} {2:F6}", X, Y, Z);
}
