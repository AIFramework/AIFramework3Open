using System;
using System.Runtime.CompilerServices;

namespace AI.Statistics;

/// <summary>
/// Численные примитивы, которые используются сквозь весь статистический
/// модуль: устойчивый log-sum-exp, одно-проходный Welford для
/// среднего/дисперсии, NaN-safe редьюсеры и бинарный поиск по
/// отсортированному массиву.
/// </summary>
/// <remarks>
/// Все методы чисто функциональные и потокобезопасные — не хранят
/// никакого общего состояния.
/// </remarks>
public static class StatUtils
{
    #region log-sum-exp

    /// <summary>
    /// log(exp(a) + exp(b)) с защитой от переполнения.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double LogSumExp(double a, double b)
    {
        if (double.IsNegativeInfinity(a)) return b;
        if (double.IsNegativeInfinity(b)) return a;
        if (a >= b) return a + Math.Log(1.0 + Math.Exp(b - a));
        return b + Math.Log(1.0 + Math.Exp(a - b));
    }

    /// <summary>
    /// log(sum(exp(logs))). Численно устойчивая версия: вычитает
    /// максимум перед экспонентой, чтобы не переполниться.
    /// </summary>
    public static double LogSumExp(ReadOnlySpan<double> logs)
    {
        if (logs.Length == 0) return double.NegativeInfinity;
        if (logs.Length == 1) return logs[0];

        double max = double.NegativeInfinity;
        for (int i = 0; i < logs.Length; i++)
            if (logs[i] > max) max = logs[i];

        if (double.IsNegativeInfinity(max)) return double.NegativeInfinity;

        double acc = 0.0;
        for (int i = 0; i < logs.Length; i++)
            acc += Math.Exp(logs[i] - max);
        return max + Math.Log(acc);
    }

    /// <summary>
    /// Softmax: exp(xᵢ − LSE(x)) — вероятности, сумма 1. Единственная реализация фреймворка; максимум вычитается
    /// (через <see cref="LogSumExp(ReadOnlySpan{double})"/>), поэтому большие и малые логиты не дают переполнения и
    /// пустого результата. Как <c>scipy.special.softmax</c>.
    /// </summary>
    /// <param name="logits">Логиты (логарифмы ненормированных весов)</param>
    /// <param name="target">Вероятности той же длины</param>
    public static void Softmax(ReadOnlySpan<double> logits, Span<double> target)
    {
        if (target.Length != logits.Length)
            throw new ArgumentException("Длины span'ов должны совпадать", nameof(target));

        // exp(xᵢ − max) / Σ: сдвиг на максимум убирает переполнение, а деление на сумму точнее, чем вычитание LSE —
        // у больших логитов LSE теряет младшие разряды (сумма вероятностей уходила от 1 на 5e-14)
        double max = double.NegativeInfinity;
        for (int i = 0; i < logits.Length; i++)
            if (logits[i] > max) max = logits[i];

        // Все логиты −∞ (все веса нулевые): распределение не определено — NaN, как scipy.special.softmax
        if (double.IsNegativeInfinity(max))
        {
            target.Fill(double.NaN);
            return;
        }

        double sum = 0;
        for (int i = 0; i < logits.Length; i++)
        {
            target[i] = Math.Exp(logits[i] - max);
            sum += target[i];
        }

        for (int i = 0; i < logits.Length; i++)
            target[i] /= sum;
    }

    /// <summary>Softmax с обратной температурой β: веса exp(β·xᵢ), нормированные к сумме 1.</summary>
    /// <param name="values">Значения</param>
    /// <param name="inverseTemperature">Обратная температура β (1/T)</param>
    /// <returns>Вероятности</returns>
    public static double[] Softmax(ReadOnlySpan<double> values, double inverseTemperature = 1.0)
    {
        var logits = new double[values.Length];
        for (int i = 0; i < values.Length; i++) logits[i] = inverseTemperature * values[i];

        var target = new double[values.Length];
        Softmax(logits, target);
        return target;
    }

    /// <summary>
    /// Log-softmax: xᵢ − LSE(x) — логарифмы вероятностей, как <c>scipy.special.log_softmax</c>.
    /// </summary>
    /// <param name="logits">Логиты</param>
    /// <param name="target">Логарифмы вероятностей той же длины</param>
    public static void LogSoftmaxValues(ReadOnlySpan<double> logits, Span<double> target)
    {
        if (target.Length != logits.Length)
            throw new ArgumentException("Длины span'ов должны совпадать", nameof(target));

        double lse = LogSumExp(logits);
        for (int i = 0; i < logits.Length; i++)
            target[i] = logits[i] - lse;
    }

    /// <summary>
    /// Прежнее имя <see cref="Softmax(ReadOnlySpan{double}, Span{double})"/>: несмотря на имя, возвращает
    /// вероятности, а не их логарифмы. Логарифмы — <see cref="LogSoftmaxValues"/>.
    /// </summary>
    [Obsolete("Возвращает softmax (вероятности), а не логарифмы: используйте Softmax; логарифмы — LogSoftmaxValues.")]
    public static void LogSoftmax(ReadOnlySpan<double> logs, Span<double> target) => Softmax(logs, target);

    /// <summary>
    /// Логистическая функция 1 / (1 + e^(−x)) без переполнения при больших |x| — единственная реализация
    /// фреймворка, как <c>scipy.special.expit</c>.
    /// </summary>
    /// <param name="x">Аргумент</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Logistic(double x) => x >= 0 ? 1 / (1 + Math.Exp(-x)) : Math.Exp(x) / (1 + Math.Exp(x));

    /// <summary>Softplus ln(1 + eˣ) без переполнения, как <c>numpy.logaddexp(0, x)</c>.</summary>
    /// <param name="x">Аргумент</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Softplus(double x) => x > 0 ? x + Math.Log(1 + Math.Exp(-x)) : Math.Log(1 + Math.Exp(x));

    #endregion

    #region Устойчивый логарифм и деление

    /// <summary>Логарифм с «подъёмом» нуля до eps (избегает -Infinity).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double SafeLog(double x, double eps = 1e-300)
        => Math.Log(x < eps ? eps : x);

    /// <summary>Заменяет ноль на <see cref="AISettings.GlobalEps"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double SafeStd(double std)
        => std == 0 ? AISettings.GlobalEps : std;

    #endregion

    #region Среднее и дисперсия

    /// <summary>
    /// Среднее, дисперсия и число значений выборки.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Два прохода: сначала среднее, затем сумма квадратов отклонений с поправкой на остаток
    /// суммы отклонений: <c>Σd² − (Σd)²/n</c>. Поправка убирает ошибку округления самого среднего,
    /// поэтому результат точен до последних знаков и на данных с большим сдвигом — там, где
    /// формула <c>E[x²] − E[x]²</c> теряет всё, а однопроходная схема Уэлфорда — семь знаков из шестнадцати.
    /// </para>
    /// <para>
    /// Края, как в numpy: выборка без значений даёт <c>(NaN, NaN, 0)</c>; из одного значения — выборочную дисперсию
    /// <c>NaN</c> (делитель n − 1 = 0) и генеральную 0. Прежде пустая выборка давала (0, 0, 0), одна точка — дисперсию 0.
    /// </para>
    /// <para>
    /// <c>NaN</c> по умолчанию попадает в результат (среднее и дисперсия — <c>NaN</c>), как в numpy. Пропуск — явно:
    /// <paramref name="skipNaN"/> = <c>true</c> или область <see cref="NaNPolicy.Skip"/>; тогда <c>count</c> — число
    /// оставшихся значений. Прежде пропуск был умолчанием.
    /// </para>
    /// </remarks>
    /// <param name="data">Выборка.</param>
    /// <param name="skipNaN">Не включать <c>NaN</c> в расчёт; <c>null</c> — по <see cref="NaNPolicy"/> (по умолчанию включать).</param>
    /// <param name="unbiased">Выборочная дисперсия (делитель n − 1) вместо генеральной (n).</param>
    public static (double mean, double variance, int count) MeanAndVariance(
        ReadOnlySpan<double> data, bool? skipNaN = null, bool unbiased = true)
    {
        bool skip = NaNPolicy.Resolve(skipNaN);
        double sum = 0.0;
        int n = 0;

        for (int i = 0; i < data.Length; i++)
        {
            double x = data[i];
            if (skip && double.IsNaN(x)) continue;

            n++;
            sum += x;
        }

        if (n == 0) return (double.NaN, double.NaN, 0);

        double mean = sum / n;

        if (n == 1) return (mean, double.IsNaN(mean) || unbiased ? double.NaN : 0.0, 1);

        double squares = 0.0, rest = 0.0;

        for (int i = 0; i < data.Length; i++)
        {
            double x = data[i];
            if (skip && double.IsNaN(x)) continue;

            double d = x - mean;
            squares += d * d;
            rest += d;
        }

        double m2 = Math.Max(0.0, squares - (rest * rest / n));

        return (mean, m2 / (unbiased ? n - 1 : n), n);
    }

    /// <summary>Среднее, дисперсия и число значений.</summary>
    [Obsolete("Используйте StatUtils.MeanAndVariance: два прохода точнее на данных со сдвигом.")]
    public static (double mean, double variance, int count) Welford(
        ReadOnlySpan<double> data, bool skipNaN = true, bool unbiased = true)
        => MeanAndVariance(data, skipNaN, unbiased);

    #endregion

    #region Бинарный поиск

    /// <summary>
    /// Первый индекс в отсортированном по возрастанию массиве, для
    /// которого sorted[i] &gt;= value. Если все меньше — length.
    /// </summary>
    public static int LowerBound(ReadOnlySpan<double> sortedAsc, double value)
    {
        int lo = 0, hi = sortedAsc.Length;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (sortedAsc[mid] < value) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    #endregion
}
