using System;
using System.Globalization;
using AI.Units;
using AI.HighLevelFunctions;
using Matrix = AI.DataStructs.Algebraic.Matrix;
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
/// <see cref="ToVector()"/> и <see cref="FromVector"/>.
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
    [Obsolete("Используйте AngleDegrees (или AngleRadians): прежний арккосинус терял углы меньше 10⁻⁸.")]
    public double AngleTo(Vector3 other) => AngleDegrees(other);

    /// <summary>Угол с другим вектором в радианах, [0; π]; NaN, если один из векторов нулевой</summary>
    /// <param name="other">Второй вектор</param>
    /// <remarks>Формула ядра <see cref="AnalyticGeometryFunctions.AngleRadians(ReadOnlySpan{double}, ReadOnlySpan{double})"/>:
    /// равна atan2(|a×b|, a·b) и не теряет малые углы.</remarks>
    public double AngleRadians(Vector3 other)
    {
        ReadOnlySpan<double> a = [X, Y, Z];
        ReadOnlySpan<double> b = [other.X, other.Y, other.Z];
        return AnalyticGeometryFunctions.AngleRadians(a, b);
    }

    /// <summary>Угол с другим вектором в градусах, [0; 180]; NaN, если один из векторов нулевой</summary>
    /// <param name="other">Второй вектор</param>
    public double AngleDegrees(Vector3 other) => AngleRadians(other) * Angles.DegreesPerRadian;

    /// <summary>
    /// Два единичных вектора, перпендикулярных этому единичному вектору и друг другу: правая тройка (E1, E2, this)
    /// </summary>
    /// <remarks>Без ветвления по малой компоненте и без деления на неё (Дафф и соавторы, 2017); вектор должен быть
    /// единичным.</remarks>
    public (Vector3 E1, Vector3 E2) OrthonormalBasis()
    {
        double sign = Z >= 0 ? 1.0 : -1.0;
        double a = -1.0 / (sign + Z);
        double b = X * Y * a;

        return (
            new Vector3(1 + (sign * X * X * a), sign * b, -sign * X),
            new Vector3(b, sign + (Y * Y * a), -Y));
    }

    /// <summary>
    /// Двугранный угол по четырём точкам p0–p1–p2–p3 в радианах, (−π; π]: угол между плоскостями (p0, p1, p2) и
    /// (p1, p2, p3) вокруг оси p1→p2, положительный по правилу правой руки (соглашение IUPAC для торсионных углов)
    /// </summary>
    /// <param name="p0">Первая точка</param>
    /// <param name="p1">Вторая точка (начало оси)</param>
    /// <param name="p2">Третья точка (конец оси)</param>
    /// <param name="p3">Четвёртая точка</param>
    public static double DihedralRadians(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
    {
        Vector3 b1 = p1 - p0, b2 = p2 - p1, b3 = p3 - p2;
        Vector3 n1 = b1.Cross(b2), n2 = b2.Cross(b3);
        return Math.Atan2(n1.Cross(n2).Dot(b2.Normalized), n1.Dot(n2));
    }

    /// <summary>Зеркальное отражение точки в плоскости через <paramref name="planePoint"/> с единичной нормалью</summary>
    /// <param name="planePoint">Точка плоскости</param>
    /// <param name="unitNormal">Единичная нормаль плоскости</param>
    public Vector3 ReflectAcross(Vector3 planePoint, Vector3 unitNormal) => this - (unitNormal * (2 * (this - planePoint).Dot(unitNormal)));

    /// <summary>Произведение матрицы 3×3 на вектор M·v</summary>
    /// <param name="matrix">Матрица 3×3</param>
    /// <param name="vector">Вектор</param>
    public static Vector3 Transform(Matrix matrix, Vector3 vector)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        if (matrix.Height != 3 || matrix.Width != 3)
            throw new ArgumentException("Ожидается матрица 3×3", nameof(matrix));

        return new Vector3(
            (matrix[0, 0] * vector.X) + (matrix[0, 1] * vector.Y) + (matrix[0, 2] * vector.Z),
            (matrix[1, 0] * vector.X) + (matrix[1, 1] * vector.Y) + (matrix[1, 2] * vector.Z),
            (matrix[2, 0] * vector.X) + (matrix[2, 1] * vector.Y) + (matrix[2, 2] * vector.Z));
    }

    /// <summary>Произведение транспонированной матрицы 3×3 на вектор Mᵀ·v (обратный поворот)</summary>
    /// <param name="matrix">Матрица 3×3</param>
    /// <param name="vector">Вектор</param>
    public static Vector3 TransformTransposed(Matrix matrix, Vector3 vector)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        if (matrix.Height != 3 || matrix.Width != 3)
            throw new ArgumentException("Ожидается матрица 3×3", nameof(matrix));

        return new Vector3(
            (matrix[0, 0] * vector.X) + (matrix[1, 0] * vector.Y) + (matrix[2, 0] * vector.Z),
            (matrix[0, 1] * vector.X) + (matrix[1, 1] * vector.Y) + (matrix[2, 1] * vector.Z),
            (matrix[0, 2] * vector.X) + (matrix[1, 2] * vector.Y) + (matrix[2, 2] * vector.Z));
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

    /// <summary>
    /// Мост старого слоя: точка плоскости (длина 2, z = 0) или пространства (длина 3)
    /// </summary>
    /// <param name="vector">Вектор длины 2 или 3</param>
    /// <param name="name">Имя параметра для сообщения об ошибке</param>
    internal static Vector3 FromPoint(Vector vector, string name)
    {
        ArgumentNullException.ThrowIfNull(vector, name);

        return vector.Count switch
        {
            2 => new Vector3(vector[0], vector[1], 0),
            3 => new Vector3(vector[0], vector[1], vector[2]),
            _ => throw new ArgumentException($"Ожидается точка размерности 2 или 3, а не {vector.Count}", name),
        };
    }

    /// <summary>Мост старого слоя: вектор фреймворка размерности 2 (без z) или 3</summary>
    /// <param name="dimension">2 или 3</param>
    internal Vector ToVector(int dimension) => dimension == 2 ? new Vector(X, Y) : new Vector(X, Y, Z);

    /// <summary>Координаты через пробел</summary>
    public override string ToString()
        => string.Format(CultureInfo.InvariantCulture, "{0:F6} {1:F6} {2:F6}", X, Y, Z);
}
