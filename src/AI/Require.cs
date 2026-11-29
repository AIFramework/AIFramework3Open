using System;
using System.Collections.Generic;

namespace AI;

/// <summary>
/// Проверки аргументов — одна реализация на фреймворк: конечное, положительное, неотрицательное, вероятность,
/// диапазон, непустой набор. Нарушение — <see cref="ArgumentOutOfRangeException"/> (для пустого набора —
/// <see cref="ArgumentException"/>) с именем аргумента и самим значением.
/// </summary>
/// <remarks>
/// Прежде такие проверки были записаны заново в AI.Psychology (<c>Internal/Numerics</c>), AI.Microwave
/// (<c>Guard</c>, <c>Wave</c>, <c>MultipathChannel</c>) и AI.Biology. <c>NaN</c> не проходит ни одну проверку
/// чисел: все сравнения с ним ложны, и условия записаны так, чтобы это означало отказ.
/// </remarks>
public static class Require
{
    /// <summary>Значение — конечное число (не NaN и не бесконечность).</summary>
    /// <param name="value">Значение</param>
    /// <param name="name">Имя аргумента</param>
    public static void Finite(double value, string name)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(name, value, "Значение должно быть конечным числом");
    }

    /// <summary>Значение — конечное и больше нуля.</summary>
    /// <param name="value">Значение</param>
    /// <param name="name">Имя аргумента</param>
    public static void Positive(double value, string name)
    {
        if (!(value > 0) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(name, value, "Значение должно быть конечным и положительным");
    }

    /// <summary>Значение — конечное и не меньше нуля.</summary>
    /// <param name="value">Значение</param>
    /// <param name="name">Имя аргумента</param>
    public static void NonNegative(double value, string name)
    {
        if (!(value >= 0) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(name, value, "Значение должно быть конечным и неотрицательным");
    }

    /// <summary>Значение — вероятность, отрезок [0; 1].</summary>
    /// <param name="value">Значение</param>
    /// <param name="name">Имя аргумента</param>
    public static void Probability(double value, string name)
    {
        if (!(value >= 0 && value <= 1))
            throw new ArgumentOutOfRangeException(name, value, "Вероятность лежит на отрезке [0; 1]");
    }

    /// <summary>Значение лежит на отрезке [<paramref name="lower"/>; <paramref name="upper"/>].</summary>
    /// <param name="value">Значение</param>
    /// <param name="lower">Нижняя граница</param>
    /// <param name="upper">Верхняя граница</param>
    /// <param name="name">Имя аргумента</param>
    public static void InRange(double value, double lower, double upper, string name)
    {
        if (!(value >= lower && value <= upper))
            throw new ArgumentOutOfRangeException(name, value, $"Значение должно лежать на отрезке [{lower}; {upper}]");
    }

    /// <summary>Набор задан и не пуст.</summary>
    /// <param name="items">Набор</param>
    /// <param name="name">Имя аргумента</param>
    public static void NotEmpty<T>(IReadOnlyCollection<T> items, string name)
    {
        ArgumentNullException.ThrowIfNull(items, name);
        if (items.Count == 0)
            throw new ArgumentException("Набор не должен быть пустым", name);
    }
}
