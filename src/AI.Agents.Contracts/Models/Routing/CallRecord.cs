namespace AI.Agents.Contracts.Models.Routing;

/// <summary>
/// Итог одного вызова маршрутизатора для журнала (<see cref="IRoutingJournal"/>): пишется на каждый итог, в том
/// числе на отказ без вызова модели. Показная часть — без настоящих id; служебная — для учета и разбора.
/// </summary>
public sealed record CallRecord
{
    /// <summary>Когда закончился вызов.</summary>
    public required DateTimeOffset At { get; init; }

    /// <summary>Роль вызова.</summary>
    public required ModelRole Role { get; init; }

    /// <summary>Режим (не заданный в вызове — <see cref="ModelMatrix.DefaultMode"/>).</summary>
    public required string Mode { get; init; }

    /// <summary>Вид задачи вызова (<see cref="ModelAsk.TaskKind"/>).</summary>
    public string? TaskKind { get; init; }

    /// <summary>Вид точной строки цепочек, которая взята; <see langword="null"/> — общая строка.</summary>
    public string? ChainTaskKind { get; init; }

    /// <summary>Статус итога.</summary>
    public required LlmStatus Status { get; init; }

    /// <summary>Код сбоя итога; <see langword="null"/> — сбоя нет.</summary>
    public LlmFailure? Failure { get; init; }

    /// <summary>Ответ по схеме: итог последней ячейки; по каждой ячейке — <see cref="CallAttempt.Structured"/>.</summary>
    public StructuredOutcome? Structured { get; init; }

    /// <summary>Показная часть.</summary>
    public required CallShown Shown { get; init; }

    /// <summary>Служебная часть.</summary>
    public required CallService Service { get; init; }
}

/// <summary>Показная часть итога вызова: только то, что можно показать человеку.</summary>
public sealed record CallShown
{
    /// <summary>Модель для показа; <see langword="null"/> — модель не вызывалась.</summary>
    public ShownModel? Model { get; init; }

    /// <summary>Текст сбоя для человека (<see cref="LlmAnswer.FailureText"/>); <see langword="null"/> — сбоя нет.</summary>
    public string? Text { get; init; }
}

/// <summary>Служебная часть итога вызова: настоящие id, имена у провайдера и сырые тексты.</summary>
public sealed record CallService
{
    /// <summary>Ячейка итога (<c>модель@провайдер</c>); <see langword="null"/> — модель не вызывалась.</summary>
    public string? Cell { get; init; }

    /// <summary>Имя модели у провайдера по ответу (<see cref="LlmAnswer.Model"/>).</summary>
    public string? ProviderModel { get; init; }

    /// <summary>Сырой текст сбоя (<see cref="LlmAnswer.FailureDetail"/>).</summary>
    public string? Detail { get; init; }

    /// <summary>Попытки по ячейкам в порядке вызова; пусто — модель не вызывалась.</summary>
    public required IReadOnlyList<CallAttempt> Attempts { get; init; }
}

/// <summary>Одна попытка вызова на ячейке.</summary>
public sealed record CallAttempt
{
    /// <summary>Ячейка (<c>модель@провайдер</c>).</summary>
    public required string Cell { get; init; }

    /// <summary>Статус ответа ячейки (после проверок маршрутизатора).</summary>
    public required LlmStatus Status { get; init; }

    /// <summary>Код сбоя ячейки; <see langword="null"/> — сбоя нет.</summary>
    public LlmFailure? Failure { get; init; }

    /// <summary>Ответ по схеме на этой ячейке: способ, был ли повтор, перечень несоответствий.</summary>
    public StructuredOutcome? Structured { get; init; }

    /// <summary>Сырой текст сбоя ячейки.</summary>
    public string? Detail { get; init; }
}
