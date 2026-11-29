using System;
using AI.HighLevelFunctions;
using AI.Statistics;

namespace AI.Econometrics.Numerics;

/// <summary>
/// Специальные функции и линейная алгебра, нужные экономическим моделям.
/// </summary>
/// <remarks>
/// Класс внутренний: наружу торчат доменные модели, а не математика.
/// Вынесен отдельно, потому что одни и те же функции нужны сразу нескольким
/// моделям — <c>LogGamma</c> для BG/NBD и Gamma-Gamma, <c>Hyp2F1</c> для
/// BG/NBD и Pareto/NBD, нормальное распределение для реальных опционов и
/// доверительных интервалов Каплана — Мейера.
/// </remarks>
internal static class EconMath
{
    /// <summary>Дигамма-функция (логарифмическая производная гамма-функции).</summary>
    /// <param name="x">Аргумент, <c>x &gt; 0</c>.</param>
    public static double Digamma(double x)
    {
        double result = 0;

        // Рекуррентно поднимаем аргумент до области, где асимптотика точна
        while (x < 6)
        {
            result -= 1.0 / x;
            x += 1;
        }

        double inv = 1.0 / x;
        double inv2 = inv * inv;
        return result + Math.Log(x) - (0.5 * inv)
             - (inv2 * ((1.0 / 12) - (inv2 * ((1.0 / 120) - (inv2 / 252)))));
    }

    /// <summary>
    /// Гипергеометрическая функция Гаусса <c>2F1(a, b; c; z)</c> степенным рядом.
    /// </summary>
    /// <param name="a">Первый верхний параметр.</param>
    /// <param name="b">Второй верхний параметр.</param>
    /// <param name="c">Нижний параметр.</param>
    /// <param name="z">Аргумент, требуется <c>|z| &lt; 1</c>.</param>
    /// <remarks>
    /// <para>
    /// В моделях BG/NBD и Pareto/NBD аргумент имеет вид <c>t / (a + T + t)</c> либо <c>(a - b) / (a + t)</c> и лежит
    /// внутри круга сходимости, но может подходить к единице. Поэтому при z &lt; 0 применяется преобразование
    /// Пфаффа, при z &gt; 0,9 и нецелом c − a − b — переход к 1 − z; в остальных случаях суммируется ряд.
    /// </para>
    /// <para>Ряд, не сошедшийся за миллион членов (целое c − a − b у самой единицы), даёт NaN, а не обрывок суммы.</para>
    /// </remarks>
    public static double Hyp2F1(double a, double b, double c, double z)
    {
        if (!(Math.Abs(z) < 1)) return double.NaN;

        // Отрицательный аргумент — преобразование Пфаффа к w = z/(z − 1) ∈ (0, ½)
        if (z < 0) return Math.Pow(1 - z, -a) * Hyp2F1Series(a, c - b, c, z / (z - 1));

        if (z <= 0.9) return Hyp2F1Series(a, b, c, z);

        // У единицы ряд сходится как zⁿ (при z = 0,999999 — десятки миллионов членов). Прежде он молча
        // обрывался на 20 000 членах: 370,5 вместо 2 353,2. При нецелом c − a − b — переход к 1 − z (DLMF 15.8.4)
        double gap = c - a - b;
        if (Math.Abs(gap - Math.Round(gap)) > 1e-8)
        {
            double w = 1 - z;
            double first = SignedGammaRatio([c, gap], [c - a, c - b]) * Hyp2F1Series(a, b, 1 - gap, w);
            double second = SignedGammaRatio([c, -gap], [a, b]) * Math.Pow(w, gap) * Hyp2F1Series(c - a, c - b, 1 + gap, w);
            return first + second;
        }

        // Целое c − a − b у единицы: прямой ряд, но с явным отказом (NaN), если он не сходится
        return Hyp2F1Series(a, b, c, z);
    }

    /// <summary>Гипергеометрический ряд; NaN, если за отведённое число членов он не сошёлся.</summary>
    private static double Hyp2F1Series(double a, double b, double c, double z)
    {
        double term = 1.0;
        double sum = 1.0;

        for (int n = 0; n < 1_000_000; n++)
        {
            term *= (a + n) * (b + n) / ((c + n) * (n + 1)) * z;
            sum += term;
            if (term == 0 || Math.Abs(term) < 1e-16 * Math.Abs(sum)) return sum;
        }

        return double.NaN;
    }

    /// <summary>Π Γ(верх) / Π Γ(низ) через логарифмы модулей и знаки (аргументы могут быть отрицательными).</summary>
    private static double SignedGammaRatio(double[] numerator, double[] denominator)
    {
        double logSum = 0, sign = 1;

        foreach (double x in numerator)
        {
            (double log, double s) = SignedLogGamma(x);
            logSum += log;
            sign *= s;
        }

        foreach (double x in denominator)
        {
            // 1/Γ в полюсе равна нулю: слагаемое пропадает
            if (x <= 0 && x == Math.Floor(x)) return 0;

            (double log, double s) = SignedLogGamma(x);
            logSum -= log;
            sign *= s;
        }

        return sign * Math.Exp(logSum);
    }

    /// <summary>ln|Γ(x)| и знак Γ(x).</summary>
    private static (double Log, double Sign) SignedLogGamma(double x)
    {
        if (x > 0) return (SpecialFunctions.LogGamma(x), 1);

        // Отражение: Γ(x)·Γ(1 − x) = π / sin(πx)
        double sine = Math.Sin(Math.PI * x);
        return (Math.Log(Math.PI / Math.Abs(sine)) - SpecialFunctions.LogGamma(1 - x), Math.Sign(sine));
    }

    /// <summary>Плотность стандартного нормального распределения.</summary>
    public static double NormalPdf(double x) => StatInference.NormalPdf(x);

    /// <summary>Функция распределения стандартного нормального закона.</summary>
    public static double NormalCdf(double x) => StatInference.NormalCdf(x);

    /// <summary>Квантиль стандартного нормального распределения.</summary>
    /// <remarks>
    /// Алгоритм Acklam переехал в <see cref="StatInference.NormalQuantile"/>: он точнее
    /// прежней рациональной аппроксимации ядра, поэтому реализация осталась одна.
    /// </remarks>
    /// <param name="p">Уровень вероятности из интервала (0; 1).</param>
    public static double NormalInv(double p) => StatInference.NormalQuantile(p);

    /// <summary>Ограничение значения отрезком.</summary>
    public static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;
}
