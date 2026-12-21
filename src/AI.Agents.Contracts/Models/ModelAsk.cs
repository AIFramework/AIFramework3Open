using System.Text.Json;
using AI.Agents.Contracts.Tools;

namespace AI.Agents.Contracts.Models;

/// <summary>
/// Запрос к модели через <see cref="IModelPort"/>: роль вместо имени модели, сообщения частями, инструменты
/// описаниями <see cref="ToolSpec"/>.
/// </summary>
public sealed record ModelAsk
{
    private readonly double? _temperature;
    private readonly ReasoningLevel? _reasoning;

    /// <summary>Роль модели; саму модель на роль выбирает реализация порта.</summary>
    public required ModelRole Role { get; init; }

    /// <summary>Сообщения разговора по порядку.</summary>
    public required IReadOnlyList<ModelMessage> Messages { get; init; }

    /// <summary>
    /// Как обращаться с инструментами. Задается на каждый запрос явно: синтез идет с <see cref="ToolMode.None"/>,
    /// шаг цикла — с <see cref="ToolMode.Auto"/>, принудительный финал — с <see cref="ToolMode.Required"/> или
    /// <see cref="ToolMode.Named"/>.
    /// </summary>
    public required ToolMode ToolMode { get; init; }

    /// <summary>Инструменты для нативного вызова; <see langword="null"/>: без инструментов.</summary>
    public IReadOnlyList<ToolSpec>? Tools { get; init; }

    /// <summary>Какой инструмент звать при <see cref="ToolMode.Named"/> (<see cref="ToolSpec.Name"/>); иначе <see langword="null"/>.</summary>
    public string? ToolName { get; init; }

    /// <summary>
    /// JSON Schema (подмножество <see cref="ResponseSchema"/>), по которой модель обязана ответить;
    /// <see langword="null"/>: ответ свободный. При схеме итог <see cref="LlmStatus.Ok"/> значит, что
    /// <see cref="LlmAnswer.Text"/> — JSON значения, прошедшего проверку схемы (<see cref="SchemaCall"/>); не прошло после
    /// повтора — <see cref="LlmStatus.Failed"/> с кодом <see cref="LlmFailure.SchemaViolation"/> и перечнем в
    /// <see cref="LlmAnswer.Structured"/>; обрыв — <see cref="LlmStatus.Truncated"/> без значения; пустой ответ —
    /// <see cref="LlmStatus.Empty"/>; сбой провайдера — <see cref="LlmStatus.Failed"/> со своим кодом.
    /// </summary>
    public JsonElement? Schema { get; init; }

    /// <summary>Имя схемы: в журнал и в <c>json_schema.name</c> провайдера; <see langword="null"/>: «response».</summary>
    public string? SchemaName { get; init; }

    /// <summary>
    /// Способ выдачи ответа по схеме, уже выбранный тем, кто запустил <see cref="SchemaCall"/>. Задан — порт только
    /// передает запрос (родной режим — <c>response_format</c>), не проверяет и не повторяет. <see langword="null"/> при
    /// <see cref="Schema"/> — порт сам запускает <see cref="SchemaCall"/> со способом
    /// <see cref="SchemaDelivery.NativeSchema"/>.
    /// </summary>
    public SchemaDelivery? Delivery { get; init; }

    /// <summary>Предел токенов ответа; <see langword="null"/>: предел выбирает реализация порта.</summary>
    public int? MaxTokens { get; init; }

    /// <summary>
    /// Вид задачи для условий допуска ячеек матрицы (<c>Routing.CellAdmission.TaskKinds</c>); <see langword="null"/>:
    /// не задан, подходит любая ячейка.
    /// </summary>
    public string? TaskKind { get; init; }

    /// <summary>
    /// Режим вызова для матрицы моделей (<c>Routing.ModelMatrix.Modes</c>), например <c>personal</c>, <c>work</c>,
    /// <c>contour</c>; <see langword="null"/>: <c>work</c>. Режим решает, какие провайдеры допустимы; режима нет в
    /// матрице — вызов кончается кодом <see cref="LlmFailure.UnknownMode"/>, а не идет в другой режим.
    /// </summary>
    public string? Mode { get; init; }

    /// <summary>
    /// Температура выборки, от 0 (самый вероятный ответ: классификация, ответ по схеме); <see langword="null"/>:
    /// выбирает реализация порта.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Значение отрицательное или не число.</exception>
    public double? Temperature
    {
        get => _temperature;
        init => _temperature = value is null || (double.IsFinite(value.Value) && value.Value >= 0)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Temperature), value, "Температура — конечное число не меньше 0.");
    }

    /// <summary>Сколько модели размышлять; <see langword="null"/>: выбирает реализация порта.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Задано <see cref="ReasoningLevel.Unknown"/>: «не выбрано» — это
    /// <see langword="null"/>, а не значение.</exception>
    public ReasoningLevel? Reasoning
    {
        get => _reasoning;
        init => _reasoning = value != ReasoningLevel.Unknown
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Reasoning), value, "Уровень размышления не задан: вместо Unknown передайте null.");
    }
}
