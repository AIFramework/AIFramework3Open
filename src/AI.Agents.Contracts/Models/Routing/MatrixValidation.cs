using System.Text.Json.Serialization;

namespace AI.Agents.Contracts.Models.Routing;

/// <summary>Итог проверки матрицы: ошибки запрещают загрузку, предупреждения — нет.</summary>
public sealed record MatrixValidation
{
    /// <summary>Ошибки.</summary>
    public required IReadOnlyList<MatrixIssue> Errors { get; init; }

    /// <summary>Предупреждения.</summary>
    public required IReadOnlyList<MatrixIssue> Warnings { get; init; }

    /// <summary>Ошибок нет: матрица загрузится.</summary>
    public bool IsValid => Errors.Count == 0;
}

/// <summary>Замечание проверки матрицы.</summary>
public sealed record MatrixIssue
{
    /// <summary>Вид.</summary>
    public required MatrixIssueKind Kind { get; init; }

    /// <summary>Путь в JSON, например <c>$.aif.models.m-small.cells[0].price.input</c>.</summary>
    public required string Path { get; init; }

    /// <summary>Объяснение для человека.</summary>
    public required string Message { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"{Path}: {Message}";
}

/// <summary>Вид замечания проверки матрицы.</summary>
[JsonConverter(typeof(StrictEnumConverter<MatrixIssueKind>))]
public enum MatrixIssueKind
{
    /// <summary>Не задано.</summary>
    Unknown = 0,

    /// <summary>Ошибка: версия схемы не поддерживается.</summary>
    SchemaVersion,

    /// <summary>Ошибка: нет обязательного поля или у него не тот вид.</summary>
    Missing,

    /// <summary>Ошибка: незнакомое поле (опечатка не должна тихо выключать условие).</summary>
    UnknownField,

    /// <summary>
    /// Ошибка: противоречие — ячейка задана дважды, модель дважды в цепочке, отрицательная цена, окно или предел
    /// ответа не больше нуля, ответ больше окна, N &lt; 1, T ≤ 0, предел стоимости без цены, ячейка расширяет
    /// режимы своего провайдера.
    /// </summary>
    Contradiction,

    /// <summary>Ошибка: у роли пустая цепочка (схема 1) либо цепочек нет.</summary>
    EmptyChain,

    /// <summary>Ошибка: в цепочке модель, которой нет в разделе models.</summary>
    UnknownModel,

    /// <summary>
    /// Ошибка: у модели нет включенной ячейки, допустимой для роли (и режима), в чьей цепочке она стоит.
    /// </summary>
    NoAdmissibleCells,

    /// <summary>
    /// Предупреждение: ячейки одной модели в разных валютах. Цены не сравниваются; замеры и пределы — в валюте
    /// своей ячейки.
    /// </summary>
    MixedCurrency,

    /// <summary>Ошибка (схема 2): ссылка на режим, которого нет в разделе modes.</summary>
    UnknownMode,

    /// <summary>Ошибка (схема 2): ячейка ссылается на провайдера, которого нет в разделе providers.</summary>
    UnknownProvider,

    /// <summary>
    /// Ошибка (схема 2): у роли не объявлена цепочка для режима. Каждая пара «роль × режим» объявляется явно;
    /// пустая цепочка — тоже объявление (роль в режиме недоступна).
    /// </summary>
    UndeclaredPair,

    /// <summary>
    /// Ошибка (схема 2): провайдер с выходом наружу допущен в режим, где выход наружу запрещен. Значит, ячейка
    /// этого провайдера могла бы попасть в цепочку такого режима.
    /// </summary>
    OutboundInClosedMode,

    /// <summary>Ошибка (схема 2): вид задачи точной цепочки (<c>taskChains</c>) не объявлен в <c>taskKinds</c>.</summary>
    UndeclaredTaskKind,

    /// <summary>
    /// Ошибка: два значения под одним ключом — повтор имени свойства JSON в <c>chains</c> или <c>taskChains</c> или
    /// повтор вида в <c>taskKinds</c>. Иначе одно из двух молча потерялось бы.
    /// </summary>
    DuplicateKey,

    /// <summary>Ошибка (схема 2): точная цепочка у роли, которой нет в <c>chains</c>: не к чему вернуться без вида.</summary>
    ExactWithoutGeneral,

    /// <summary>
    /// Ошибка (схема 2): точная цепочка пуста. Точная строка задает модели вида; закрыть роль в режиме — пустая общая
    /// цепочка.
    /// </summary>
    EmptyExactChain,

    /// <summary>
    /// Ошибка (схема 2): в одной книге точные цепочки и сужение ячеек по виду (<c>admission.taskKinds</c>) — два места
    /// одного выбора.
    /// </summary>
    ExactWithCellTaskKinds,

    /// <summary>
    /// Предупреждение: поле устарело (непустые <c>admission.roles</c>, <c>admission.taskKinds</c>) — работает до 5.0, в
    /// тексте сказано, чем заменить.
    /// </summary>
    Deprecated,
}
