namespace AI.Agents.Contracts.Models.Routing;

/// <summary>
/// Выбранная строка цепочек книги (<see cref="ModelMatrix.ChainFor"/>): модели по порядку и их ячейки, уже допущенные
/// в режиме, — или отказ без вызова модели. Одно место выбора для маршрутизатора AIF и для обхода цепочек продукта.
/// </summary>
public sealed record ChainRow
{
    /// <summary>Роль вызова.</summary>
    public required ModelRole Role { get; init; }

    /// <summary>Режим (имя из книги; не заданный в вызове — <see cref="ModelMatrix.DefaultMode"/>).</summary>
    public required string Mode { get; init; }

    /// <summary>Вид задачи точной строки (<c>taskChains</c>); <see langword="null"/> — взята общая строка роли.</summary>
    public string? TaskKind { get; init; }

    /// <summary>Модели выбранной строки по порядку, как в книге; при отказе — пусто.</summary>
    public required IReadOnlyList<string> Models { get; init; }

    /// <summary>
    /// Ячейки по порядку цепочки (модель за моделью, в модели — порядок файла): включенные, допущенные в режим
    /// провайдером и ячейкой. Требования самого запроса (инструменты, окно, предел ответа) проверяет вызывающий.
    /// </summary>
    public required IReadOnlyList<ModelCell> Cells { get; init; }

    /// <summary>
    /// Отказ без вызова модели: <see cref="LlmFailure.UnknownMode"/>, <see cref="LlmFailure.UndeclaredTaskKind"/>,
    /// <see cref="LlmFailure.RoleUnavailable"/> (цепочка пуста); <see langword="null"/> — строка выбрана.
    /// </summary>
    public LlmFailure? Refusal { get; init; }

    /// <summary>Причина отказа для журнала и человека; <see langword="null"/> — отказа нет.</summary>
    public string? RefusalText { get; init; }
}
