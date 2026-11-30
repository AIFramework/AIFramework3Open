using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.Statistics;

/// <summary>
/// Кривая доживания Каплана — Мейера: моменты событий, оценка доли доживших, интервал Гринвуда (лог-лог), число
/// под риском и событий.
/// </summary>
/// <param name="Times">Моменты событий по возрастанию</param>
/// <param name="Survival">Доля доживших сразу после каждого момента</param>
/// <param name="Lower">Нижняя граница интервала</param>
/// <param name="Upper">Верхняя граница интервала</param>
/// <param name="AtRisk">Число под риском в каждый момент</param>
/// <param name="Events">Число событий в каждый момент</param>
/// <param name="MedianSurvivalTime">Первый момент, где доля доживших не больше ½; NaN, если не достигнута</param>
/// <param name="ConfidenceLevel">Уровень доверия интервала</param>
public sealed record KaplanMeierCurve(
    double[] Times, double[] Survival, double[] Lower, double[] Upper, double[] AtRisk, double[] Events,
    double MedianSurvivalTime, double ConfidenceLevel)
{
    /// <summary>Значение ступенчатой кривой в момент <paramref name="time"/> (1 до первого события).</summary>
    /// <param name="time">Момент времени</param>
    public double SurvivalAt(double time)
    {
        double s = 1.0;
        for (int i = 0; i < Times.Length && Times[i] <= time; i++) s = Survival[i];
        return s;
    }

    /// <summary>Ограниченное среднее время жизни — площадь под кривой на [0; tau]; определено всегда, в отличие от медианы.</summary>
    /// <param name="tau">Правая граница</param>
    public double RestrictedMeanSurvival(double tau)
    {
        double area = 0, prevTime = 0, prevS = 1.0;

        for (int i = 0; i < Times.Length && Times[i] <= tau; i++)
        {
            area += prevS * (Times[i] - prevTime);
            prevTime = Times[i];
            prevS = Survival[i];
        }

        return area + (prevS * Math.Max(tau - prevTime, 0));
    }
}

/// <summary>
/// Анализ доживания — единственная реализация во фреймворке: оценка Каплана — Мейера и лог-ранговый критерий
/// (сверены с numpy-реализацией и <c>scipy.stats.logrank</c>).
/// </summary>
/// <remarks>
/// Толкования для предметных областей (удержание клиентов и т. п.) живут в своих сборках и считают через этот класс.
/// Совпадающими моменты считаются при разнице меньше 1e-12.
/// </remarks>
public static class SurvivalAnalysis
{
    private const double TieTolerance = 1e-12;

    /// <summary>
    /// Оценка Каплана — Мейера с цензурированием: S(t) = Π (1 − d/n), интервал Гринвуда в лог-лог шкале (не выходит за [0; 1]).
    /// </summary>
    /// <param name="time">Время наблюдения каждого объекта</param>
    /// <param name="observed">true — событие произошло, false — наблюдение цензурировано</param>
    /// <param name="confidenceLevel">Уровень доверия интервала</param>
    public static KaplanMeierCurve KaplanMeier(IReadOnlyList<double> time, IReadOnlyList<bool> observed, double confidenceLevel = 0.95)
    {
        Check(time, observed);

        if (time.Count == 0) throw new ArgumentException("Пустая выборка.", nameof(time));

        Require.InRange(confidenceLevel, 0, 1, nameof(confidenceLevel));
        double z = StatInference.NormalQuantile(1.0 - ((1.0 - confidenceLevel) / 2.0));

        double[] distinct = EventTimes(time, observed);
        var times = new List<double>(distinct.Length);
        var surv = new List<double>(distinct.Length);
        var lo = new List<double>(distinct.Length);
        var hi = new List<double>(distinct.Length);
        var risk = new List<double>(distinct.Length);
        var evt = new List<double>(distinct.Length);

        double s = 1.0, greenwood = 0;

        foreach (double t in distinct)
        {
            (int n, int d) = RiskAndEvents(time, observed, t, _ => true);

            if (n <= 0) continue;

            s *= 1.0 - ((double)d / n);
            if (n > d) greenwood += d / (n * (double)(n - d));

            times.Add(t);
            surv.Add(s);
            risk.Add(n);
            evt.Add(d);

            if (s is > 0 and < 1 && greenwood > 0)
            {
                double half = z * Math.Sqrt(greenwood) / Math.Abs(Math.Log(s));
                lo.Add(Math.Pow(s, Math.Exp(half)));
                hi.Add(Math.Pow(s, Math.Exp(-half)));
            }
            else
            {
                lo.Add(s);
                hi.Add(s);
            }
        }

        double median = double.NaN;

        for (int i = 0; i < surv.Count; i++)
        {
            if (surv[i] <= 0.5)
            {
                median = times[i];
                break;
            }
        }

        return new KaplanMeierCurve([.. times], [.. surv], [.. lo], [.. hi], [.. risk], [.. evt], median, confidenceLevel);
    }

    /// <summary>
    /// Лог-ранговый критерий равенства кривых двух групп: χ² с одной степенью свободы и p-значение (как
    /// <c>scipy.stats.logrank</c>, двусторонний). Пустая группа или нулевая дисперсия — (0; 1).
    /// </summary>
    /// <param name="time">Время наблюдения</param>
    /// <param name="observed">Событие произошло</param>
    /// <param name="group">Метка группы каждого объекта</param>
    /// <param name="groupA">Первая группа</param>
    /// <param name="groupB">Вторая группа</param>
    public static (double ChiSquare, double PValue) LogRank(IReadOnlyList<double> time, IReadOnlyList<bool> observed,
        IReadOnlyList<int> group, int groupA = 0, int groupB = 1)
    {
        Check(time, observed);
        ArgumentNullException.ThrowIfNull(group);

        if (group.Count != time.Count) throw new ArgumentException("Длины времени и групп различаются.", nameof(group));

        if (!group.Contains(groupA) || !group.Contains(groupB)) return (0, 1);

        double observedA = 0, expectedA = 0, variance = 0;

        foreach (double t in EventTimes(time, observed))
        {
            (int nA, int dA) = RiskAndEvents(time, observed, t, i => group[i] == groupA);
            (int nB, int dB) = RiskAndEvents(time, observed, t, i => group[i] == groupB);
            int n = nA + nB, d = dA + dB;

            if (n <= 1 || d == 0) continue;

            observedA += dA;
            expectedA += (double)d * nA / n;
            variance += (double)d * nA * nB * (n - d) / ((double)n * n * (n - 1));
        }

        if (variance <= 0) return (0, 1);

        double chi = (observedA - expectedA) * (observedA - expectedA) / variance;

        // Одна степень свободы: P(χ² > c) = 2·(1 − Φ(√c))
        return (chi, Math.Clamp(2.0 * StatInference.NormalSf(Math.Sqrt(chi)), 0, 1));
    }

    private static double[] EventTimes(IReadOnlyList<double> time, IReadOnlyList<bool> observed) =>
        [.. Enumerable.Range(0, time.Count).Where(i => observed[i]).Select(i => time[i]).Distinct().Order()];

    private static (int AtRisk, int Events) RiskAndEvents(IReadOnlyList<double> time, IReadOnlyList<bool> observed, double t, Func<int, bool> member)
    {
        int n = 0, d = 0;

        for (int i = 0; i < time.Count; i++)
        {
            if (!member(i)) continue;

            if (time[i] >= t) n++;

            if (observed[i] && Math.Abs(time[i] - t) < TieTolerance) d++;
        }

        return (n, d);
    }

    private static void Check(IReadOnlyList<double> time, IReadOnlyList<bool> observed)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(observed);

        if (time.Count != observed.Count) throw new ArgumentException("Длины времени и признака события различаются.", nameof(observed));
    }
}

/// <summary>
/// Мощность и размер выборки для сравнения двух групп по нормальному приближению (двусторонний критерий) —
/// единственная реализация во фреймворке.
/// </summary>
/// <remarks>
/// Доли — без объединённой дисперсии: n = (z₁₋α/₂ + z₁₋β)²·(p₁q₁ + p₂q₂)/(p₂ − p₁)². Средние — z-приближение:
/// n = 2(z₁₋α/₂ + z₁₋β)²σ²/δ² (statsmodels <c>TTestIndPower</c> по t-распределению даёт на 1–2 больше при малых n).
/// </remarks>
public static class PowerAnalysis
{
    /// <summary>Размер каждой группы для обнаружения разницы долей p₁ → p₂.</summary>
    /// <param name="p1">Доля в контроле</param>
    /// <param name="p2">Доля в тестовой группе</param>
    /// <param name="alpha">Уровень значимости (двусторонний)</param>
    /// <param name="power">Мощность</param>
    public static int SampleSizeForProportions(double p1, double p2, double alpha = 0.05, double power = 0.8)
    {
        Require.InRange(p1, 0, 1, nameof(p1));
        Require.InRange(p2, 0, 1, nameof(p2));

        if (p1 == p2) throw new ArgumentException("Доли не различаются — размер выборки бесконечен.", nameof(p2));

        double k = Z(alpha, power);
        double delta = p2 - p1;
        return (int)Math.Ceiling(k * k * ((p1 * (1 - p1)) + (p2 * (1 - p2))) / (delta * delta));
    }

    /// <summary>Размер каждой группы для обнаружения разницы средних δ при стандартном отклонении σ.</summary>
    /// <param name="delta">Разница средних</param>
    /// <param name="standardDeviation">Стандартное отклонение</param>
    /// <param name="alpha">Уровень значимости (двусторонний)</param>
    /// <param name="power">Мощность</param>
    public static int SampleSizeForMeans(double delta, double standardDeviation, double alpha = 0.05, double power = 0.8)
    {
        Require.Positive(standardDeviation, nameof(standardDeviation));

        if (delta == 0 || !double.IsFinite(delta)) throw new ArgumentException("Разница средних должна быть ненулевой.", nameof(delta));

        double k = Z(alpha, power);
        return (int)Math.Ceiling(2 * k * k * standardDeviation * standardDeviation / (delta * delta));
    }

    /// <summary>
    /// Наименьшая абсолютная разница долей, обнаруживаемая на группах по <paramref name="perGroup"/> при базовой доле p₁
    /// (уравнение решается простой итерацией: дисперсия зависит от самой разницы).
    /// </summary>
    /// <param name="p1">Доля в контроле</param>
    /// <param name="perGroup">Размер группы</param>
    /// <param name="alpha">Уровень значимости (двусторонний)</param>
    /// <param name="power">Мощность</param>
    public static double MinimumDetectableDifference(double p1, int perGroup, double alpha = 0.05, double power = 0.8)
    {
        Require.InRange(p1, 0, 1, nameof(p1));

        if (perGroup < 2) throw new ArgumentException("Размер группы должен быть не меньше двух.", nameof(perGroup));

        double k = Z(alpha, power), delta = 0;

        for (int iteration = 0; iteration < 8; iteration++)
        {
            double p2 = Math.Clamp(p1 + delta, 1e-6, 1 - 1e-6);
            delta = k * Math.Sqrt(((p1 * (1 - p1)) + (p2 * (1 - p2))) / perGroup);
        }

        return delta;
    }

    private static double Z(double alpha, double power)
    {
        Require.InRange(alpha, 0, 1, nameof(alpha));
        Require.InRange(power, 0, 1, nameof(power));
        return StatInference.NormalQuantile(1 - (alpha / 2)) + StatInference.NormalQuantile(power);
    }
}
