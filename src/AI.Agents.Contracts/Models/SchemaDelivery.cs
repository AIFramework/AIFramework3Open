using System.Text.Json.Serialization;

namespace AI.Agents.Contracts.Models;

/// <summary>
/// Способ, которым модель выдает ответ по схеме (<see cref="ModelAsk.Schema"/>). Это поле ячейки книги моделей
/// (<c>schemaDelivery</c>), а не ветка по имени модели: способ меняется в данных.
/// </summary>
[JsonConverter(typeof(StrictEnumConverter<SchemaDelivery>))]
public enum SchemaDelivery
{
    /// <summary>Не задано.</summary>
    Unknown = 0,

    /// <summary>Родной режим провайдера: <c>response_format: json_schema</c>. В книге — <c>native_schema</c>.</summary>
    NativeSchema,

    /// <summary>Вызов инструмента <see cref="SchemaCall.ToolName"/> с параметрами по схеме. В книге — <c>tool_call</c>.</summary>
    ToolCall,

    /// <summary>Свободный текст с просьбой ответить JSON по схеме и разбором. В книге — <c>text</c>.</summary>
    Text,
}

/// <summary>Как прошел ответ по схеме у одной ячейки (одного порта).</summary>
public sealed record StructuredOutcome
{
    /// <summary>Имя схемы (<see cref="ModelAsk.SchemaName"/>); <see langword="null"/>: не задано.</summary>
    public string? SchemaName { get; init; }

    /// <summary>Способ выдачи.</summary>
    public required SchemaDelivery Delivery { get; init; }

    /// <summary>Был повтор с замечанием.</summary>
    public bool Retried { get; init; }

    /// <summary>Нарушения последнего ответа; <see langword="null"/>: значение верно или до проверки не дошло (сбой, обрыв).</summary>
    public IReadOnlyList<SchemaIssue>? Issues { get; init; }
}
