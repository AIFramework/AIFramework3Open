using AI.Extensions;
using System;
using System.Collections.Generic;

namespace AI.Statistics;

/// <summary>
/// Разбиение выборки: обучающая и тестовая части, блоки перекрёстной проверки — по алгоритмам sklearn.
/// </summary>
/// <remarks>
/// Функции отдают номера объектов, а не сами объекты: так одно разбиение годится для матриц, таблиц и списков.
/// Перемешивание — <see cref="ShuffleExtensions"/> (Фишер — Йетс сверху вниз); генератор <c>null</c> — без перемешивания.
/// Номера совпадают со sklearn при перемешивании выключенном; при включённом совпадает алгоритм, а сами числа
/// зависят от генератора (у numpy он другой).
/// </remarks>
public static class DataSplit
{
    /// <summary>
    /// Обучающая и тестовая части — как <c>sklearn.model_selection.train_test_split(test_size, shuffle)</c>.
    /// </summary>
    /// <param name="count">Число объектов.</param>
    /// <param name="testFraction">Доля тестовой части от 0 до 1; тестовых объектов ⌈доля · n⌉.</param>
    /// <param name="random">Генератор перемешивания; <c>null</c> — без перемешивания.</param>
    /// <returns>
    /// С перемешиванием тестовая часть — первые ⌈доля · n⌉ номеров перестановки, обучающая — остальные; без
    /// перемешивания обучающая часть — первые объекты по порядку, тестовая — последние.
    /// </returns>
    public static (int[] Train, int[] Test) TrainTest(int count, double testFraction, Random random)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (!(testFraction >= 0 && testFraction <= 1))
            throw new ArgumentOutOfRangeException(nameof(testFraction), "Доля тестовой части лежит в [0, 1]");

        int testCount = (int)Math.Ceiling(testFraction * count);
        int trainCount = count - testCount;

        if (random == null)
            return (Range(0, trainCount), Range(trainCount, count));

        int[] order = random.Permutation(count);

        return (order[testCount..], order[..testCount]);
    }

    /// <summary>
    /// Номер блока каждого объекта — как <c>sklearn.model_selection.KFold(n_splits, shuffle)</c>.
    /// </summary>
    /// <param name="count">Число объектов.</param>
    /// <param name="folds">Число блоков, от 2 до числа объектов.</param>
    /// <param name="random">Генератор перемешивания; <c>null</c> — без перемешивания.</param>
    /// <returns>
    /// Блоки идут подряд по (перемешанному) порядку; первые <c>n mod k</c> блоков на объект больше остальных.
    /// </returns>
    public static int[] KFold(int count, int folds, Random random)
    {
        RequireFolds(folds, count);

        int[] order = random == null ? Range(0, count) : random.Permutation(count);
        var assignment = new int[count];
        int position = 0;

        for (int fold = 0; fold < folds; fold++)
        {
            int size = (count / folds) + (fold < count % folds ? 1 : 0);

            for (int i = 0; i < size; i++) assignment[order[position++]] = fold;
        }

        return assignment;
    }

    /// <summary>
    /// Номер блока каждого объекта с сохранением долей классов —
    /// как <c>sklearn.model_selection.StratifiedKFold(n_splits, shuffle)</c>.
    /// </summary>
    /// <param name="labels">Метки классов.</param>
    /// <param name="folds">Число блоков: не меньше 2 и не больше размера самого крупного класса.</param>
    /// <param name="random">Генератор перемешивания; <c>null</c> — без перемешивания.</param>
    /// <remarks>
    /// Классы нумеруются в порядке первого появления. Объекты, упорядоченные по классу, раздаются блокам по кругу —
    /// так определяется, сколько объектов каждого класса получит блок. Внутри класса номера блоков идут подряд по
    /// порядку объектов, а с генератором — перемешиваются (для каждого класса по очереди).
    /// </remarks>
    public static int[] StratifiedKFold(IReadOnlyList<int> labels, int folds, Random random)
    {
        ArgumentNullException.ThrowIfNull(labels);

        if (folds < 2)
            throw new ArgumentOutOfRangeException(nameof(folds), "Блоков должно быть не меньше двух");

        var codes = new Dictionary<int, int>();
        var encoded = new int[labels.Count];

        for (int i = 0; i < labels.Count; i++)
        {
            if (!codes.TryGetValue(labels[i], out int code))
            {
                code = codes.Count;
                codes.Add(labels[i], code);
            }

            encoded[i] = code;
        }

        int classes = codes.Count;
        var counts = new int[classes];

        foreach (int code in encoded) counts[code]++;

        int largest = 0;

        foreach (int c in counts) largest = Math.Max(largest, c);

        if (folds > largest)
            throw new ArgumentOutOfRangeException(nameof(folds), $"Блоков {folds}, а в самом крупном классе {largest} объектов");

        // allocation[fold, class]: сколько объектов класса получает блок, если упорядоченные по классу объекты
        // раздать блокам по кругу (sklearn: bincount(y_order[i::n_splits])).
        var allocation = new int[folds, classes];
        int position = 0;

        for (int code = 0; code < classes; code++)
        {
            for (int i = 0; i < counts[code]; i++, position++) allocation[position % folds, code]++;
        }

        var assignment = new int[labels.Count];

        for (int code = 0; code < classes; code++)
        {
            var foldsForClass = new int[counts[code]];
            int filled = 0;

            for (int fold = 0; fold < folds; fold++)
            {
                for (int i = 0; i < allocation[fold, code]; i++) foldsForClass[filled++] = fold;
            }

            if (random != null) foldsForClass.Shuffle(random);

            int next = 0;

            for (int i = 0; i < encoded.Length; i++)
            {
                if (encoded[i] == code) assignment[i] = foldsForClass[next++];
            }
        }

        return assignment;
    }

    /// <summary>
    /// Обучающие и проверочные номера одного блока, по возрастанию — как пара, которую отдаёт <c>split</c> sklearn.
    /// </summary>
    /// <param name="assignment">Номер блока каждого объекта (<see cref="KFold"/>, <see cref="StratifiedKFold"/>).</param>
    /// <param name="fold">Блок, который становится проверочным.</param>
    public static (int[] Train, int[] Test) Fold(IReadOnlyList<int> assignment, int fold)
    {
        ArgumentNullException.ThrowIfNull(assignment);

        var train = new List<int>(assignment.Count);
        var test = new List<int>();

        for (int i = 0; i < assignment.Count; i++)
        {
            if (assignment[i] == fold) test.Add(i);
            else train.Add(i);
        }

        return (train.ToArray(), test.ToArray());
    }

    private static void RequireFolds(int folds, int count)
    {
        if (folds < 2)
            throw new ArgumentOutOfRangeException(nameof(folds), "Блоков должно быть не меньше двух");

        if (folds > count)
            throw new ArgumentOutOfRangeException(nameof(folds), $"Блоков {folds}, а объектов {count}");
    }

    private static int[] Range(int start, int end)
    {
        var items = new int[end - start];

        for (int i = 0; i < items.Length; i++) items[i] = start + i;

        return items;
    }
}
