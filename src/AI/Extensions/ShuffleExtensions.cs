using System;
using System.Collections.Generic;

namespace AI.Extensions;

/// <summary>
/// Перемешивание Фишера — Йетса: одна реализация на весь фреймворк.
/// </summary>
/// <remarks>
/// Проход сверху вниз: для <c>i = n − 1 … 1</c> элемент <c>i</c> меняется местами со случайным <c>j ∈ [0, i]</c>
/// (<c>random.Next(i + 1)</c>) — как <c>numpy.random.shuffle</c> и сэмплер V2 (<c>RandomSampler</c>). Прежний проход
/// снизу вверх давал при том же зерне другую перестановку. <c>System.Random.Shuffle</c> идёт сверху вниз по другой
/// формуле (<c>Next(i, n)</c>) и тоже даёт другую перестановку, поэтому во фреймворке им не пользуются.
/// </remarks>
public static class ShuffleExtensions
{
    /// <summary>Перемешивает элементы на месте.</summary>
    /// <param name="data">Элементы.</param>
    /// <param name="random">Генератор.</param>
    public static void Shuffle<T>(this Span<T> data, Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        for (int i = data.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (data[i], data[j]) = (data[j], data[i]);
        }
    }

    /// <summary>Перемешивает массив на месте.</summary>
    /// <param name="data">Массив.</param>
    /// <param name="random">Генератор.</param>
    public static void Shuffle<T>(this T[] data, Random random) => data.AsSpan().Shuffle(random);

    /// <summary>Перемешивает список на месте.</summary>
    /// <param name="data">Список.</param>
    /// <param name="random">Генератор.</param>
    public static void Shuffle<T>(this IList<T> data, Random random)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(random);

        if (data is T[] array)
        {
            array.AsSpan().Shuffle(random);
            return;
        }

        if (data is List<T> list)
        {
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list).Shuffle(random);
            return;
        }

        var copy = new T[data.Count];
        data.CopyTo(copy, 0);
        copy.AsSpan().Shuffle(random);

        for (int i = 0; i < copy.Length; i++) data[i] = copy[i];
    }

    /// <summary>Перемешивает массив на месте.</summary>
    /// <param name="data">Массив.</param>
    /// <param name="seed">Зерно генератора; <c>null</c> — случайное.</param>
    public static void Shuffle<T>(this T[] data, int? seed = null) => data.Shuffle(Generator(seed));

    /// <summary>Перемешивает список на месте.</summary>
    /// <param name="data">Список.</param>
    /// <param name="seed">Зерно генератора; <c>null</c> — случайное.</param>
    public static void Shuffle<T>(this IList<T> data, int? seed = null) => data.Shuffle(Generator(seed));

    /// <summary>
    /// Случайная перестановка <c>0 … count − 1</c> — как <c>numpy.random.permutation(count)</c>.
    /// </summary>
    /// <param name="random">Генератор.</param>
    /// <param name="count">Длина перестановки.</param>
    public static int[] Permutation(this Random random, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        var order = new int[count];

        for (int i = 0; i < count; i++) order[i] = i;

        order.AsSpan().Shuffle(random);

        return order;
    }

    private static Random Generator(int? seed) => seed == null ? new Random() : new Random(seed.Value);
}
