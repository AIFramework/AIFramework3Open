using System.Collections.Concurrent;
using AI.Agents.Contracts.Models.Routing;
using AI.LLM.Infrastructure.Resilience;

namespace AI.Agents.Interop.Models.Routing;

/// <summary>
/// Состояние выключения ячеек в памяти — на <see cref="CooldownPool{T}"/>, том же механизме, что выключает ключи и
/// прокси: N сбоев подряд — срок T, после срока проба, сбой на пробе — снова срок, удача — счет в ноль.
/// </summary>
/// <remarks>Одна копия процесса. Для нескольких копий продукт подставляет общее хранилище через <see cref="ICellStateStore"/>.</remarks>
/// <param name="time">Часы; <see langword="null"/>: <see cref="TimeProvider.System"/>.</param>
public sealed class InMemoryCellStateStore(TimeProvider? time = null) : ICellStateStore
{
    private readonly ConcurrentDictionary<ModelCell, CooldownPool<ModelCell>> _pools = new(ReferenceEqualityComparer.Instance);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <inheritdoc/>
    public ValueTask<CellState> GetAsync(ModelCell cell, CancellationToken cancellationToken)
    {
        PoolEntryHealth health = PoolOf(cell).Snapshot()[0];
        return ValueTask.FromResult(new CellState
        {
            Available = !health.IsCooling, IsProbe = health.IsProbe, ConsecutiveFailures = health.ConsecutiveFailures, CoolingUntil = health.CoolingUntil,
        });
    }

    /// <inheritdoc/>
    public ValueTask ReportAsync(ModelCell cell, CellFailure? failure, CancellationToken cancellationToken)
    {
        CooldownPool<ModelCell> pool = PoolOf(cell);
        var lease = new PoolLease<ModelCell>(0, cell);
        if (failure is { } f)
            pool.ReportFailure(lease, cell.Cooldown.Cooldown, f.ToString());
        else
            pool.ReportSuccess(lease);
        return ValueTask.CompletedTask;
    }

    private CooldownPool<ModelCell> PoolOf(ModelCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return _pools.GetOrAdd(cell, c => new CooldownPool<ModelCell>([c], c.Cooldown.FailuresBeforeCooldown, _time));
    }
}

/// <summary>
/// Замеры вызовов в памяти: корзины длины контекста по степеням двойки (до 4К, 8К, …, 1М и больше), в каждой —
/// скользящее окно последних вызовов. Ячейки сравниваются только внутри одной корзины.
/// </summary>
/// <param name="window">Сколько последних вызовов ячейки держать в корзине.</param>
/// <param name="minCalls">Меньше стольких замеров — сводки нет, порядок статический.</param>
public sealed class InMemoryCellMeasurements(int window = 50, int minCalls = 5) : ICellMeasurements
{
    private const int SmallestBucket = 12;
    private const int LargestBucket = 20;

    private readonly int _window = window >= 1 ? window : throw new ArgumentOutOfRangeException(nameof(window));
    private readonly int _minCalls = minCalls >= 1 ? minCalls : throw new ArgumentOutOfRangeException(nameof(minCalls));
    private readonly Dictionary<(ModelCell Cell, int Bucket), Queue<CellMeasurement>> _buckets = [];
    private readonly object _gate = new();

    /// <summary>Корзина длины контекста: показатель степени двойки, от 12 (до 4К) до 20 (1М и больше).</summary>
    /// <param name="contextTokens">Длина контекста, токены.</param>
    public static int BucketOf(long contextTokens) =>
        Math.Clamp(contextTokens <= 1 ? 0 : 64 - System.Numerics.BitOperations.LeadingZeroCount((ulong)(contextTokens - 1)), SmallestBucket, LargestBucket);

    /// <inheritdoc/>
    public ValueTask RecordAsync(CellMeasurement measurement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        lock (_gate)
        {
            var key = (measurement.Cell, BucketOf(measurement.ContextTokens));
            if (!_buckets.TryGetValue(key, out Queue<CellMeasurement>? queue))
                _buckets[key] = queue = new Queue<CellMeasurement>();
            queue.Enqueue(measurement);
            while (queue.Count > _window)
                queue.Dequeue();
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask<CellStats?> StatsAsync(ModelCell cell, long contextTokens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cell);
        CellMeasurement[] calls;
        lock (_gate)
            calls = _buckets.TryGetValue((cell, BucketOf(contextTokens)), out Queue<CellMeasurement>? queue) ? [.. queue] : [];

        if (calls.Length < _minCalls)
            return ValueTask.FromResult<CellStats?>(null);

        TimeSpan[] ttft = [.. calls.Where(c => c.TimeToFirstToken != null).Select(c => c.TimeToFirstToken!.Value)];
        double[] speed = [.. calls.Where(c => c.TokensPerSecond != null).Select(c => c.TokensPerSecond!.Value)];
        return ValueTask.FromResult<CellStats?>(new CellStats
        {
            Calls = calls.Length,
            FailureRate = (double)calls.Count(c => c.Failure != null) / calls.Length,
            TimeToFirstToken = ttft.Length == 0 ? null : TimeSpan.FromTicks((long)ttft.Average(t => t.Ticks)),
            TokensPerSecond = speed.Length == 0 ? null : speed.Average(),
            MeanCost = cell.Price == null ? null : calls.Average(c => cell.Price.Cost(c.UncachedInputTokens, c.CachedInputTokens, c.OutputTokens)),
        });
    }
}
