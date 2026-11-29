using AI.Statistics;

namespace AI.Simulation.DiscreteEvent;

/// <summary>
/// Накопитель среднего по наблюдениям
/// </summary>
/// <remarks>
/// Считает среднее по выборке значений — время ожидания, длину очереди в момент прихода
/// и прочие величины, наблюдаемые в отдельные моменты.
/// </remarks>
public sealed class Tally
{
    private readonly RunningMoments _moments = new();
    private double _minimum = double.PositiveInfinity;
    private double _maximum = double.NegativeInfinity;

    /// <summary>Число наблюдений</summary>
    public int Count => (int)_moments.Count;

    /// <summary>Среднее значение; без наблюдений — 0</summary>
    public double Mean => Count == 0 ? 0 : _moments.Mean;

    /// <summary>Наименьшее значение</summary>
    public double Minimum => Count == 0 ? 0 : _minimum;

    /// <summary>Наибольшее значение</summary>
    public double Maximum => Count == 0 ? 0 : _maximum;

    /// <summary>Выборочное стандартное отклонение (делитель n − 1); меньше двух наблюдений — 0</summary>
    /// <remarks>
    /// Потоковый канон <see cref="RunningMoments"/>. Прежде — наивная формула (Σx² − (Σx)²/n)/(n − 1): на значениях
    /// уровня 1e9 с разбросом 0,3 она давала 15,08 (на уровне 1e8 — 0)
    /// </remarks>
    public double StandardDeviation => Count < 2 ? 0 : Math.Sqrt(_moments.SampleVariance);

    /// <summary>Добавляет наблюдение</summary>
    /// <param name="value">Значение</param>
    public void Observe(double value)
    {
        _moments.Add(value);
        _minimum = Math.Min(_minimum, value);
        _maximum = Math.Max(_maximum, value);
    }

    /// <summary>Забывает все наблюдения — например, накопленные за разгонный участок</summary>
    public void Reset()
    {
        _moments.Reset();
        _minimum = double.PositiveInfinity;
        _maximum = double.NegativeInfinity;
    }
}

/// <summary>
/// Накопитель среднего по времени
/// </summary>
/// <remarks>
/// Средняя длина очереди — это не среднее по клиентам, а среднее по времени: очередь
/// длиной десять, простоявшая секунду, весит меньше очереди длиной два, простоявшей час.
/// Путаница этих двух средних — обычная ошибка в отчётах по моделированию.
/// </remarks>
public sealed class TimeWeightedAccumulator
{
    private double _area;
    private double _lastTime;
    private double _lastValue;
    private double _start;

    /// <summary>Текущее значение</summary>
    public double Current => _lastValue;

    /// <summary>Наибольшее достигнутое значение</summary>
    public double Maximum { get; private set; }

    /// <summary>Средневзвешенное по времени значение с начала наблюдения</summary>
    /// <param name="now">Текущее модельное время</param>
    public double Average(double now)
    {
        double total = _area + (_lastValue * (now - _lastTime));
        double span = now - _start;

        return span <= 0 ? 0 : total / span;
    }

    /// <summary>
    /// Начинает наблюдение заново с заданного момента, сохраняя текущее значение
    /// </summary>
    /// <remarks>
    /// Так отбрасывается разгонный участок: система стартует пустой, и первые единицы
    /// времени тянут среднее к нулю. Текущее значение не сбрасывается — очередь, накопленная
    /// к концу разгона, реальна и продолжает весить в среднем.
    /// </remarks>
    /// <param name="now">Модельное время начала наблюдения</param>
    public void Reset(double now)
    {
        _area = 0;
        _lastTime = now;
        _start = now;
        Maximum = _lastValue;
    }

    /// <summary>Обновляет значение в заданный момент</summary>
    /// <param name="now">Модельное время</param>
    /// <param name="value">Новое значение</param>
    public void Update(double now, double value)
    {
        _area += _lastValue * (now - _lastTime);
        _lastTime = now;
        _lastValue = value;
        Maximum = Math.Max(Maximum, value);
    }
}

/// <summary>
/// Ядро дискретно-событийного моделирования.
/// </summary>
/// <remarks>
/// <para>
/// Модельное время движется скачками от события к событию, а не равномерными шагами:
/// между приходом клиента и окончанием обслуживания в системе ничего не происходит,
/// и считать эти промежутки незачем. Поэтому час работы банка моделируется за доли секунды,
/// а не за час.
/// </para>
/// <para>
/// Календарь событий построен на <c>PriorityQueue</c> стандартной библиотеки: очередь
/// с приоритетом в <c>AI.Algorithms</c> создаётся с фиксированной ёмкостью, а число
/// событий в модели заранее неизвестно.
/// </para>
/// <para>
/// Порядок одновременных событий определяется номером постановки в очередь: при равном
/// времени первым выполняется запланированное раньше. Без этого правила результат зависел бы
/// от внутреннего устройства очереди и не воспроизводился.
/// </para>
/// </remarks>
public sealed class SimulationEngine
{
    private readonly PriorityQueue<Action, (double Time, long Order)> _calendar =
        new(Comparer<(double Time, long Order)>.Create((left, right) =>
        {
            int byTime = left.Time.CompareTo(right.Time);

            return byTime != 0 ? byTime : left.Order.CompareTo(right.Order);
        }));

    private long _order;

    /// <summary>Создаёт модель</summary>
    /// <param name="seed">Зерно генератора случайных чисел; нужно для воспроизводимости</param>
    public SimulationEngine(int? seed = null) => Random = seed is null ? new Random() : new Random(seed.Value);

    /// <summary>Текущее модельное время</summary>
    public double Now { get; private set; }

    /// <summary>Генератор случайных чисел модели</summary>
    public Random Random { get; }

    /// <summary>Число выполненных событий</summary>
    public long ProcessedEvents { get; private set; }

    /// <summary>Есть ли ещё запланированные события</summary>
    public bool HasEvents => _calendar.Count > 0;

    /// <summary>
    /// Планирует событие через заданное время
    /// </summary>
    /// <param name="delay">Задержка от текущего момента</param>
    /// <param name="action">Что произойдёт</param>
    public void Schedule(double delay, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        // NaN не меньше нуля, но сломал бы порядок календаря: сравнения с ним всегда ложны
        if (double.IsNaN(delay))
            throw new ArgumentOutOfRangeException(nameof(delay), "Задержка события не определена (NaN)");

        if (delay < 0)
            throw new ArgumentOutOfRangeException(nameof(delay), "Событие нельзя запланировать в прошлое");

        _calendar.Enqueue(action, (Now + delay, _order++));
    }

    /// <summary>
    /// Планирует событие на заданный момент модельного времени
    /// </summary>
    /// <param name="time">Момент</param>
    /// <param name="action">Что произойдёт</param>
    public void ScheduleAt(double time, Action action)
    {
        if (time < Now)
            throw new ArgumentOutOfRangeException(nameof(time), "Событие нельзя запланировать в прошлое");

        Schedule(time - Now, action);
    }

    /// <summary>
    /// Выполняет события до заданного момента
    /// </summary>
    /// <param name="until">Момент остановки</param>
    /// <returns>Достигнут ли указанный момент; <c>false</c>, если события кончились раньше</returns>
    public bool Run(double until)
    {
        while (_calendar.TryPeek(out _, out (double Time, long Order) key) && key.Time <= until)
        {
            Action action = _calendar.Dequeue();
            Now = key.Time;
            ProcessedEvents++;
            action();
        }

        Now = Math.Max(Now, until);

        return true;
    }

    /// <summary>Выполняет все запланированные события</summary>
    /// <param name="eventLimit">Предел числа событий</param>
    /// <remarks>
    /// Предел проверяется до извлечения события из календаря: прежде событие, на котором срабатывал предел, извлекалось
    /// и терялось, и продолжение прогона его не выполняло (5 событий, предел 2, продолжение — выполнены 1, 2, 4, 5)
    /// </remarks>
    public void RunToCompletion(long eventLimit = long.MaxValue)
    {
        while (ProcessedEvents < eventLimit
            && _calendar.TryDequeue(out Action? action, out (double Time, long Order) key))
        {
            Now = key.Time;
            ProcessedEvents++;
            action();
        }
    }

    /// <summary>Экспоненциально распределённая задержка с заданной интенсивностью</summary>
    /// <param name="rate">Интенсивность потока</param>
    public double Exponential(double rate) => AI.Statistics.RandomEngine.NextExponential(Random, rate);

    /// <summary>Равномерная задержка на отрезке</summary>
    /// <param name="low">Наименьшее значение</param>
    /// <param name="high">Наибольшее значение</param>
    public double Uniform(double low, double high) => low + (Random.NextDouble() * (high - low));
}
