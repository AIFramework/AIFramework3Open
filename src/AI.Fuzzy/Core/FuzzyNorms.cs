using System;

namespace AI.Fuzzy;

/// <summary>
/// Пара «пересечение — объединение» над степенями принадлежности (t-норма и t-конорма).
/// </summary>
public enum FuzzyNorm
{
    /// <summary>Заде: И — минимум, ИЛИ — максимум. Основная пара библиотеки.</summary>
    Zadeh,

    /// <summary>Алгебраическая: И — произведение, ИЛИ — вероятностная сумма a + b − ab.</summary>
    Product,

    /// <summary>
    /// Ягер с параметром w &gt; 0: И — 1 − min(1, (Σ(1 − μ)^w)^(1/w)), ИЛИ — min(1, (Σ μ^w)^(1/w)).
    /// При w = 1 — Лукасевич, при w → ∞ — Заде.
    /// </summary>
    Yager,
}

/// <summary>
/// Операции над степенями принадлежности — одна реализация каждой пары <see cref="FuzzyNorm"/>.
/// </summary>
/// <remarks>
/// Прежде операции были заданы трижды и по-разному: <see cref="FLV"/> — произведение и вероятностная сумма,
/// <c>FuzzySetGenerator</c> — Ягер, скрипт <c>fuzzy.and/or</c> — минимум и максимум. Теперь по умолчанию везде Заде,
/// остальные пары — явным параметром.
/// </remarks>
public static class FuzzyNorms
{
    /// <summary>Пересечение двух степеней принадлежности.</summary>
    /// <param name="a">Первая степень</param>
    /// <param name="b">Вторая степень</param>
    /// <param name="norm">Пара операций</param>
    /// <param name="w">Параметр Ягера (только для <see cref="FuzzyNorm.Yager"/>)</param>
    public static double And(double a, double b, FuzzyNorm norm = FuzzyNorm.Zadeh, double w = 2)
        => And([a, b], norm, w);

    /// <summary>Объединение двух степеней принадлежности.</summary>
    /// <param name="a">Первая степень</param>
    /// <param name="b">Вторая степень</param>
    /// <param name="norm">Пара операций</param>
    /// <param name="w">Параметр Ягера (только для <see cref="FuzzyNorm.Yager"/>)</param>
    public static double Or(double a, double b, FuzzyNorm norm = FuzzyNorm.Zadeh, double w = 2)
        => Or([a, b], norm, w);

    /// <summary>Дополнение: 1 − μ.</summary>
    public static double Not(double a) => 1 - a;

    /// <summary>Пересечение нескольких степеней принадлежности; пустой набор — 1 (нейтральный элемент).</summary>
    /// <param name="values">Степени</param>
    /// <param name="norm">Пара операций</param>
    /// <param name="w">Параметр Ягера (только для <see cref="FuzzyNorm.Yager"/>)</param>
    public static double And(ReadOnlySpan<double> values, FuzzyNorm norm = FuzzyNorm.Zadeh, double w = 2)
    {
        switch (norm)
        {
            case FuzzyNorm.Zadeh:
                double min = 1;
                foreach (double v in values) min = Math.Min(min, v);
                return min;

            case FuzzyNorm.Product:
                double product = 1;
                foreach (double v in values) product *= v;
                return product;

            case FuzzyNorm.Yager:
                RequireYager(w);
                double sum = 0;
                foreach (double v in values) sum += Math.Pow(1 - v, w);
                return 1 - Math.Min(1, Math.Pow(sum, 1 / w));

            default:
                throw new ArgumentOutOfRangeException(nameof(norm), norm, "Неизвестная пара операций");
        }
    }

    /// <summary>Объединение нескольких степеней принадлежности; пустой набор — 0 (нейтральный элемент).</summary>
    /// <param name="values">Степени</param>
    /// <param name="norm">Пара операций</param>
    /// <param name="w">Параметр Ягера (только для <see cref="FuzzyNorm.Yager"/>)</param>
    public static double Or(ReadOnlySpan<double> values, FuzzyNorm norm = FuzzyNorm.Zadeh, double w = 2)
    {
        switch (norm)
        {
            case FuzzyNorm.Zadeh:
                double max = 0;
                foreach (double v in values) max = Math.Max(max, v);
                return max;

            case FuzzyNorm.Product:
                double union = 0;
                foreach (double v in values) union = union + v - union * v;
                return union;

            case FuzzyNorm.Yager:
                RequireYager(w);
                double sum = 0;
                foreach (double v in values) sum += Math.Pow(v, w);
                return Math.Min(1, Math.Pow(sum, 1 / w));

            default:
                throw new ArgumentOutOfRangeException(nameof(norm), norm, "Неизвестная пара операций");
        }
    }

    private static void RequireYager(double w)
    {
        if (!(w > 0) || double.IsNaN(w))
            throw new ArgumentOutOfRangeException(nameof(w), w, "Параметр Ягера должен быть больше нуля");
    }
}
