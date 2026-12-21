using System.Text.Json.Serialization;

namespace AI.Agents.Contracts.Models.Routing;

/// <summary>
/// Порядок допустимых ячеек одной модели для одного вызова. Политика отвечает только за порядок: запасные
/// ячейки, выключение и повторы делает маршрутизатор.
/// </summary>
/// <remarks>
/// Ответ проверяется: любой ответ, кроме перестановки ячеек запроса, — отказ (<see cref="PolicyRefusal"/>), и
/// маршрутизатор идет статическим порядком матрицы с отметкой <see cref="RoutingMark.PolicyRefused"/>. Отмена
/// самого вызова — не отказ политики: она прекращает вызов целиком.
/// </remarks>
public interface IModelOrderPolicy
{
    /// <summary>Порядок ячеек.</summary>
    /// <param name="request">Вызов и допустимые ячейки с замерами.</param>
    /// <param name="cancellationToken">Отмена: вызова либо предела времени политики.</param>
    /// <returns>Строго перестановка <see cref="OrderRequest.Cells"/> (те же объекты ячеек).</returns>
    ValueTask<IReadOnlyList<ModelCell>> OrderAsync(OrderRequest request, CancellationToken cancellationToken);
}

/// <summary>Вход политики порядка. Несет живые ячейки матрицы, поэтому в JSON не пишется.</summary>
public sealed record OrderRequest
{
    /// <summary>Роль вызова.</summary>
    public required ModelRole Role { get; init; }

    /// <summary>Вид задачи; <see langword="null"/> — не задан.</summary>
    public string? TaskKind { get; init; }

    /// <summary>
    /// Режим вызова (<see cref="ModelMatrix.Modes"/>); маршрутизатор AIF задает его всегда, <see langword="null"/> —
    /// запрос собран не им. Ячейки запроса уже допустимы в режиме: ячейку, которой в режиме нет, политика вернуть не
    /// может — это отказ <see cref="PolicyRefusal.ForeignCell"/>.
    /// </summary>
    public string? Mode { get; init; }

    /// <summary>Ожидаемый вход, токены (оценка маршрутизатора).</summary>
    public required long InputTokens { get; init; }

    /// <summary>Ожидаемый выход, токены; <see langword="null"/> — запрос предел ответа не задал.</summary>
    public long? ExpectedOutputTokens { get; init; }

    /// <summary>Ожидаемая доля входа из кеша, 0 … 1.</summary>
    public required double ExpectedCacheShare { get; init; }

    /// <summary>Допустимые ячейки текущей модели в статическом порядке, условия уже проверены.</summary>
    public required IReadOnlyList<CellCandidate> Cells { get; init; }
}

/// <summary>Допустимая ячейка с живыми замерами.</summary>
public sealed record CellCandidate
{
    /// <summary>Ячейка.</summary>
    public required ModelCell Cell { get; init; }

    /// <summary>Замеры в корзине длины контекста этого вызова; <see langword="null"/> — замеров мало.</summary>
    public CellStats? Stats { get; init; }
}

/// <summary>Сводка замеров ячейки в одной корзине длины контекста.</summary>
public sealed record CellStats
{
    /// <summary>Вызовов в окне.</summary>
    public required int Calls { get; init; }

    /// <summary>Доля сбоев, 0 … 1.</summary>
    public required double FailureRate { get; init; }

    /// <summary>Среднее время до первого токена; <see langword="null"/> — не было потоковых вызовов.</summary>
    public TimeSpan? TimeToFirstToken { get; init; }

    /// <summary>Средняя скорость после первого токена, токенов в секунду; <see langword="null"/> — не измерялась.</summary>
    public double? TokensPerSecond { get; init; }

    /// <summary>
    /// Средняя стоимость вызова в валюте ячейки: токены замеров × цена ячейки; <see langword="null"/> — у ячейки нет цены.
    /// </summary>
    public decimal? MeanCost { get; init; }
}

/// <summary>Почему ответ политики отвергнут.</summary>
[JsonConverter(typeof(StrictEnumConverter<PolicyRefusal>))]
public enum PolicyRefusal
{
    /// <summary>Не задано.</summary>
    Unknown = 0,

    /// <summary>Вернула не все ячейки (или одну дважды).</summary>
    Subset,

    /// <summary>Вернула ячейку не из запроса (сравнение по ссылке).</summary>
    ForeignCell,

    /// <summary>Пустой ответ или <see langword="null"/>.</summary>
    Empty,

    /// <summary>Бросила исключение (кроме отмены самого вызова).</summary>
    Exception,

    /// <summary>Не уложилась в предел времени политики.</summary>
    Timeout,
}

/// <summary>Сбой ячейки: после N сбоев подряд ячейка выключается на срок.</summary>
[JsonConverter(typeof(StrictEnumConverter<CellFailure>))]
public enum CellFailure
{
    /// <summary>Не задано.</summary>
    Unknown = 0,

    /// <summary>Провайдер недоступен: сеть, 5xx, таймаут, прочий сбой провайдера.</summary>
    Unavailable,

    /// <summary>Ключ отвергнут: 401/403.</summary>
    KeyRefused,

    /// <summary>Квота или частота исчерпаны: 402, 429.</summary>
    QuotaExhausted,

    /// <summary>Поток оборвался после первого кадра.</summary>
    StreamBroken,

    /// <summary>Ответила не та модель: поле <c>model</c> ответа не равно <see cref="ModelCell.ProviderModel"/>.</summary>
    ModelSubstituted,

    /// <summary>Фактическая стоимость выше <see cref="CellAdmission.MaxCostPerCall"/>.</summary>
    OverPriceLimit,
}

/// <summary>Состояние выключения ячеек. По умолчанию — в памяти; для нескольких копий продукта — общее хранилище.</summary>
public interface ICellStateStore
{
    /// <summary>Состояние ячейки сейчас.</summary>
    /// <param name="cell">Ячейка.</param>
    /// <param name="cancellationToken">Отмена.</param>
    ValueTask<CellState> GetAsync(ModelCell cell, CancellationToken cancellationToken);

    /// <summary>Итог вызова ячейки.</summary>
    /// <param name="cell">Ячейка.</param>
    /// <param name="failure">Сбой; <see langword="null"/> — удача.</param>
    /// <param name="cancellationToken">Отмена.</param>
    ValueTask ReportAsync(ModelCell cell, CellFailure? failure, CancellationToken cancellationToken);
}

/// <summary>Состояние выключения ячейки.</summary>
public sealed record CellState
{
    /// <summary>Ячейку можно вызывать.</summary>
    public bool Available { get; init; }

    /// <summary>Срок вышел, следующий вызов — пробный: сбой снова выключает, удача обнуляет счет.</summary>
    public bool IsProbe { get; init; }

    /// <summary>Сбоев подряд.</summary>
    public required int ConsecutiveFailures { get; init; }

    /// <summary>До какого времени выключена; <see langword="null"/> — не выключена.</summary>
    public DateTimeOffset? CoolingUntil { get; init; }
}

/// <summary>Живые замеры вызовов ячеек.</summary>
public interface ICellMeasurements
{
    /// <summary>Записать замер вызова.</summary>
    /// <param name="measurement">Замер.</param>
    /// <param name="cancellationToken">Отмена.</param>
    ValueTask RecordAsync(CellMeasurement measurement, CancellationToken cancellationToken);

    /// <summary>Сводка в корзине длины контекста.</summary>
    /// <param name="cell">Ячейка.</param>
    /// <param name="contextTokens">Длина контекста вызова, токены.</param>
    /// <param name="cancellationToken">Отмена.</param>
    /// <returns><see langword="null"/> — замеров меньше порога: тогда порядок статический.</returns>
    ValueTask<CellStats?> StatsAsync(ModelCell cell, long contextTokens, CancellationToken cancellationToken);
}

/// <summary>
/// Замер одного вызова ячейки: токены и время. Деньги не хранятся: стоимость = токены × цена ячейки. Несет живую
/// ячейку, поэтому в JSON не пишется.
/// </summary>
public sealed record CellMeasurement
{
    /// <summary>Ячейка.</summary>
    public required ModelCell Cell { get; init; }

    /// <summary>Когда.</summary>
    public required DateTimeOffset At { get; init; }

    /// <summary>Длина контекста, токены.</summary>
    public required long ContextTokens { get; init; }

    /// <summary>Вход без кеша, токены.</summary>
    public required long UncachedInputTokens { get; init; }

    /// <summary>Вход из кеша, токены.</summary>
    public required long CachedInputTokens { get; init; }

    /// <summary>Выход, токены.</summary>
    public required long OutputTokens { get; init; }

    /// <summary>Время до первого токена; <see langword="null"/> — вызов не потоковый.</summary>
    public TimeSpan? TimeToFirstToken { get; init; }

    /// <summary>Скорость после первого токена; <see langword="null"/> — не измерялась.</summary>
    public double? TokensPerSecond { get; init; }

    /// <summary>Сбой; <see langword="null"/> — удача.</summary>
    public CellFailure? Failure { get; init; }
}

/// <summary>Журнал решений порядка ячеек.</summary>
public interface IRoutingJournal
{
    /// <summary>Записать решение.</summary>
    /// <param name="decision">Решение.</param>
    /// <param name="cancellationToken">Отмена.</param>
    ValueTask WriteAsync(RoutingDecision decision, CancellationToken cancellationToken);

    /// <summary>Записать итог вызова. По умолчанию не пишется: журнал, написанный до 4.3, итоги не принимает.</summary>
    /// <param name="record">Итог вызова.</param>
    /// <param name="cancellationToken">Отмена.</param>
    ValueTask WriteAsync(CallRecord record, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}

/// <summary>Решение порядка для одной модели одного вызова.</summary>
public sealed record RoutingDecision
{
    /// <summary>Когда.</summary>
    public required DateTimeOffset At { get; init; }

    /// <summary>Роль вызова.</summary>
    public required ModelRole Role { get; init; }

    /// <summary>Модель.</summary>
    public required string ModelId { get; init; }

    /// <summary>Имена допустимых ячеек в статическом порядке.</summary>
    public required IReadOnlyList<string> Offered { get; init; }

    /// <summary>Имена ячеек в том порядке, в котором маршрутизатор будет их вызывать.</summary>
    public required IReadOnlyList<string> Ordered { get; init; }

    /// <summary>Отказ политики; <see langword="null"/> — ответ принят или политика не вызывалась.</summary>
    public PolicyRefusal? Refusal { get; init; }

    /// <summary>Политика вызывалась (без замеров — нет).</summary>
    public bool PolicyAsked { get; init; }

    /// <summary>Вид задачи строки цепочки (<see cref="ChainRow.TaskKind"/>); <see langword="null"/> — взята общая цепочка роли.</summary>
    public string? ChainTaskKind { get; init; }
}

/// <summary>
/// Как маршрутизатор дошел до ответа. Фактическая модель — <see cref="LlmAnswer.Model"/>, стоимость —
/// <see cref="ModelUsage.Cost"/>: здесь их нет, чтобы не хранить одно в двух местах.
/// </summary>
public sealed record RoutingOutcome
{
    /// <summary>Имя ячейки, которая ответила.</summary>
    public required string Cell { get; init; }

    /// <summary>Отметки маршрутизатора.</summary>
    public required IReadOnlyList<RoutingMark> Marks { get; init; }

    /// <summary>Вид задачи строки цепочки (<see cref="ChainRow.TaskKind"/>); <see langword="null"/> — взята общая цепочка роли.</summary>
    public string? ChainTaskKind { get; init; }
}

/// <summary>Отметка маршрутизатора в итоге вызова.</summary>
[JsonConverter(typeof(StrictEnumConverter<RoutingMark>))]
public enum RoutingMark
{
    /// <summary>Не задано.</summary>
    Unknown = 0,

    /// <summary>Политика порядка отказала, ячейки шли статическим порядком.</summary>
    PolicyRefused,

    /// <summary>В ответе не было поля model: подмена модели не проверена (это не сбой).</summary>
    SubstitutionUnchecked,

    /// <summary>Замеров еще мало: ячейки шли статическим порядком, политика не вызывалась.</summary>
    StaticOrderNoStats,

    /// <summary>Попытки шли в разных валютах: стоимость не сложена (<see cref="ModelUsage.Cost"/> = null).</summary>
    MixedCurrency,

    /// <summary>Все допустимые ячейки были выключены: вызвана ближайшая к возвращению.</summary>
    AllCellsCooling,
}
