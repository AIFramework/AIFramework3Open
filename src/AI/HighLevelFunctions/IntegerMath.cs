using System;

namespace AI.HighLevelFunctions;

/// <summary>
/// Целочисленная арифметика — единственная реализация НОД во фреймворке.
/// </summary>
/// <remarks>
/// Прежде алгоритм Евклида был записан шесть раз в четырёх сборках (калькулятор и дроби ClassicMath, DeGroot в
/// Simulation, баланс уравнений Chem, скрипт), часть копий не брала модуль и давала отрицательный НОД.
/// Для <see cref="System.Numerics.BigInteger"/> — <c>BigInteger.GreatestCommonDivisor</c> из BCL.
/// </remarks>
public static class IntegerMath
{
    /// <summary>Наибольший общий делитель по модулю, как <c>math.gcd</c>: НОД(0, 0) = 0.</summary>
    /// <param name="a">Первое число</param>
    /// <param name="b">Второе число</param>
    public static long Gcd(long a, long b)
    {
        a = Math.Abs(a);
        b = Math.Abs(b);

        while (b != 0) (a, b) = (b, a % b);

        return a;
    }

    /// <summary>Наибольший общий делитель по модулю для <see cref="int"/>.</summary>
    /// <param name="a">Первое число</param>
    /// <param name="b">Второе число</param>
    public static int Gcd(int a, int b) => (int)Gcd((long)a, b);
}
