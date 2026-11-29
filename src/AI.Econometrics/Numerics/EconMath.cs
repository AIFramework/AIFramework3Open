using System;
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
    /// В моделях BG/NBD и Pareto/NBD аргумент имеет вид <c>t / (a + T + t)</c>
    /// либо <c>(a - b) / (a + t)</c> и всегда лежит строго внутри круга
    /// сходимости, поэтому продолжения ряда не требуется.
    /// </remarks>
    public static double Hyp2F1(double a, double b, double c, double z)
    {
        if (Math.Abs(z) >= 1) return double.NaN;

        double term = 1.0;
        double sum = 1.0;

        for (int n = 0; n < 20000; n++)
        {
            term *= (a + n) * (b + n) / ((c + n) * (n + 1)) * z;
            sum += term;
            if (Math.Abs(term) < 1e-14 * Math.Abs(sum)) break;
        }

        return sum;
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
