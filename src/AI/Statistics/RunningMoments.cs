using System;

namespace AI.Statistics;

/// <summary>
/// Потоковые среднее и дисперсия: значения приходят по одному и не хранятся.
/// </summary>
/// <remarks>
/// <para>
/// Схема Уэлфорда над значениями, сдвинутыми на первое наблюдение. Сдвиг — поправка к самой схеме: на данных
/// с большим общим уровнем (время в секундах эпохи, координаты UTM) разности с первым наблюдением точны,
/// и Уэлфорд работает с малыми числами. Наивная формула <c>(Σx² − (Σx)²/n)/(n − 1)</c> на сдвиге 1e9 теряет
/// все знаки: разброс 0,3 при уровне 1e9 она возвращает как 15 или 0.
/// </para>
/// <para>
/// Когда выборка уже в памяти, точнее два прохода — <see cref="StatUtils.MeanAndVariance"/>; этот тип — для
/// накопителей, где хранить значения нельзя (статистика имитационной модели, долгий поток измерений).
/// </para>
/// <para>
/// Края: без наблюдений среднее и дисперсии — <c>NaN</c>; выборочная дисперсия одного наблюдения — <c>NaN</c>
/// (делитель n − 1 = 0), генеральная — 0. <c>NaN</c> в потоке делает результат <c>NaN</c>.
/// </para>
/// </remarks>
public sealed class RunningMoments
{
    private double _shift;
    private double _mean;
    private double _m2;

    /// <summary>Число наблюдений.</summary>
    public long Count { get; private set; }

    /// <summary>Среднее; без наблюдений — <c>NaN</c>.</summary>
    public double Mean => Count == 0 ? double.NaN : _shift + _mean;

    /// <summary>Сумма квадратов отклонений от среднего; без наблюдений — 0.</summary>
    public double SumOfSquaredDeviations => _m2;

    /// <summary>Выборочная дисперсия (делитель n − 1); меньше двух наблюдений — <c>NaN</c>.</summary>
    public double SampleVariance => Count < 2 ? double.NaN : _m2 / (Count - 1);

    /// <summary>Генеральная дисперсия (делитель n); без наблюдений — <c>NaN</c>.</summary>
    public double PopulationVariance => Count == 0 ? double.NaN : _m2 / Count;

    /// <summary>Добавляет наблюдение.</summary>
    /// <param name="value">Значение.</param>
    public void Add(double value)
    {
        if (Count == 0) _shift = value;

        double shifted = value - _shift;
        Count++;

        double delta = shifted - _mean;
        _mean += delta / Count;
        _m2 += delta * (shifted - _mean);
    }

    /// <summary>Забывает все наблюдения.</summary>
    public void Reset()
    {
        Count = 0;
        _shift = 0;
        _mean = 0;
        _m2 = 0;
    }
}
