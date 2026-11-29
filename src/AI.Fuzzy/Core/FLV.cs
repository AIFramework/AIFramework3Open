using System;

namespace AI.Fuzzy;

/// <summary>
/// Нечетка логическая переменная(FLV)
/// </summary>
[Serializable]
public class FLV
{
    private double _flv;

    /// <summary>
    /// Нечеткая логическая переменная
    /// </summary>
    public double Flv
    {
        get => _flv;
        set
        {
            if (value > 1) _flv = 1;
            else if (value < 0) _flv = 0;
            else _flv = value;
        }

    }
    /// <summary>
    /// Конструктор по умолчанию
    /// </summary>
    public FLV()
    {
        _flv = 0;
    }

    /// <summary>
    /// Инициализация double
    /// </summary>
    public static implicit operator FLV(double data) => new FLV(data);
    /// <summary>
    /// Инициализация float
    /// </summary>
    public static implicit operator FLV(float data) => new FLV(data);
    /// <summary>
    /// Инициализация int
    /// </summary>
    public static implicit operator FLV(int data) => new FLV(data);
    /// <summary>
    /// Инициализация double
    /// </summary>
    public static implicit operator double(FLV data) => data._flv;

    /// <summary>
    /// Конструктор
    /// </summary>
    /// <param name="flv">численное значение нечеткой переменной</param>
    public FLV(double flv)
    {
        _flv = flv;
    }
    ///Не 
    public static FLV operator !(FLV a)
    {
        return new FLV(1.0 - a._flv);
    }
    /// <summary>
    /// И по Заде (минимум). Прежде — произведение; другая пара — <see cref="And(FLV, FLV, FuzzyNorm, double)"/>.
    /// </summary>
    public static FLV operator &(FLV a, FLV b)
    {
        return And(a, b);
    }
    /// <summary>
    /// ИЛИ по Заде (максимум). Прежде — вероятностная сумма; другая пара — <see cref="Or(FLV, FLV, FuzzyNorm, double)"/>.
    /// </summary>
    public static FLV operator |(FLV a, FLV b)
    {
        return Or(a, b);
    }

    /// <summary>И с явной парой операций.</summary>
    public static FLV And(FLV a, FLV b, FuzzyNorm norm = FuzzyNorm.Zadeh, double w = 2)
    {
        return new FLV(FuzzyNorms.And(a._flv, b._flv, norm, w));
    }

    /// <summary>ИЛИ с явной парой операций.</summary>
    public static FLV Or(FLV a, FLV b, FuzzyNorm norm = FuzzyNorm.Zadeh, double w = 2)
    {
        return new FLV(FuzzyNorms.Or(a._flv, b._flv, norm, w));
    }

    /// <summary>
    /// Импликация Клини
    /// </summary>
    public static FLV KDImplication(FLV @if, FLV then)
    {
        return Math.Max(1 - @if, then);
    }

    /// <summary>
    /// Импликация Гогена
    /// </summary>
    public static FLV GImplication(FLV @if, FLV then)
    {
        return @if > 0 ? Math.Min(1, then / @if) : 1;
    }

    /// <summary>
    /// Импликация Мамдани
    /// </summary>
    public static FLV MamdaniImplication(FLV @if, FLV then)
    {
        return FuzzyNorms.And(@if, then);
    }

    /// <summary>
    /// Импликация Ларсена (произведение степеней истинности условия и следствия).
    /// </summary>
    public static double LarsenImplication(double @if, double then)
    {
        return FuzzyNorms.And(@if, then, FuzzyNorm.Product);
    }


}
