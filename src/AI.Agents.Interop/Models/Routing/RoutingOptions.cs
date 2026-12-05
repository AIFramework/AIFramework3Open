using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;

namespace AI.Agents.Interop.Models.Routing;

/// <summary>Настройки маршрутизатора матрицы: политика порядка, порты состояния, замеров и журнала, часы.</summary>
/// <remarks>Все порты необязательны: по умолчанию состояние и замеры хранятся в памяти, журнала нет.</remarks>
public sealed record RoutingOptions
{
    /// <summary>Политика порядка ячеек; <see langword="null"/>: статический порядок матрицы.</summary>
    public IModelOrderPolicy? Policy { get; init; }

    /// <summary>Предел времени политики на одну модель вызова; превышение — отказ <see cref="PolicyRefusal.Timeout"/>.</summary>
    public TimeSpan PolicyTimeout { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>Состояние выключения ячеек; <see langword="null"/>: в памяти (<see cref="InMemoryCellStateStore"/>).</summary>
    public ICellStateStore? State { get; init; }

    /// <summary>Замеры вызовов; <see langword="null"/>: в памяти (<see cref="InMemoryCellMeasurements"/>).</summary>
    public ICellMeasurements? Measurements { get; init; }

    /// <summary>Журнал решений порядка; <see langword="null"/>: не пишется.</summary>
    public IRoutingJournal? Journal { get; init; }

    /// <summary>Часы; <see langword="null"/>: <see cref="TimeProvider.System"/>.</summary>
    public TimeProvider? Time { get; init; }

    /// <summary>
    /// Сверять поле <c>model</c> ответа с <see cref="ModelCell.ProviderModel"/>: расхождение — сбой
    /// <see cref="CellFailure.ModelSubstituted"/>. Выключено только у адаптера старых цепочек, где имени модели у
    /// провайдера нет.
    /// </summary>
    public bool CheckSubstitution { get; init; } = true;

    /// <summary>
    /// Оценка входа вызова в токенах — для окна контекста, корзины замеров и политики; <see langword="null"/>:
    /// <see cref="EstimateInputTokens(ModelAsk)"/>.
    /// </summary>
    public Func<ModelAsk, long>? InputEstimate { get; init; }

    /// <summary>
    /// Оценка входа по умолчанию: символы текстовых частей сообщений, деленные на 4. Это оценка, а не подсчет:
    /// точное число знает только провайдер, и оно приходит в <see cref="ModelUsage.InputTokens"/> уже после вызова.
    /// </summary>
    /// <param name="ask">Запрос.</param>
    public static long EstimateInputTokens(ModelAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        return (TextLength(ask, cachedOnly: false) + 3) / 4;
    }

    /// <summary>Доля текста запроса, помеченного для кеша провайдера (<see cref="ModelMessage.Cache"/>), 0 … 1.</summary>
    /// <param name="ask">Запрос.</param>
    public static double CacheShare(ModelAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        long total = TextLength(ask, cachedOnly: false);
        return total == 0 ? 0 : (double)TextLength(ask, cachedOnly: true) / total;
    }

    private static long TextLength(ModelAsk ask, bool cachedOnly) =>
        ask.Messages.Where(m => !cachedOnly || m.Cache)
            .SelectMany(m => m.Parts).OfType<MessagePart.Text>().Sum(p => (long)p.Content.Length);
}
