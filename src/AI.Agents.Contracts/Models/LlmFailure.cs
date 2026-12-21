using System.Text.Json.Serialization;

namespace AI.Agents.Contracts.Models;

/// <summary>
/// Машинный код сбоя вызова модели. Решения принимаются по коду; текст для человека едет рядом, в
/// <see cref="LlmAnswer.FailureText"/>.
/// </summary>
[JsonConverter(typeof(StrictEnumConverter<LlmFailure>))]
public enum LlmFailure
{
    /// <summary>Не задано.</summary>
    Unknown = 0,

    /// <summary>Запрос не помещается в окно модели.</summary>
    ContextOverflow,

    /// <summary>Превышен предел частоты запросов.</summary>
    RateLimit,

    /// <summary>Провайдер отказал: модель недоступна, запрос отклонен.</summary>
    ProviderRefusal,

    /// <summary>Нет доступа: ключ, права, баланс.</summary>
    Access,

    /// <summary>Сеть: соединение, тайм-аут.</summary>
    Network,

    /// <summary>
    /// Запрос отменен не вызывающим (провайдером, промежуточным узлом). Отмену токеном вызывающего порт
    /// сообщает исключением <see cref="OperationCanceledException"/>, как принято в .NET.
    /// </summary>
    Cancelled,

    /// <summary>Прочий сбой.</summary>
    Other,

    /// <summary>
    /// Ответ не того вида, что просили. С 4.3 порты AIF этот код не выдают: ответ не по схеме — это
    /// <see cref="SchemaViolation"/>. Значение остается ради совместимости (удалять значения нельзя).
    /// </summary>
    InvalidOutput,

    /// <summary>
    /// Модель замолчала: первый фрагмент потока не пришел в срок или поток встал посреди ответа (сторож потока).
    /// Действие на стороне провайдера могло начаться; повтор решает вызывающий.
    /// </summary>
    Stalled,

    /// <summary>
    /// Режима вызова (<see cref="ModelAsk.Mode"/>) нет в матрице моделей. Модель не вызывалась; другой режим не
    /// подставляется.
    /// </summary>
    UnknownMode,

    /// <summary>
    /// Роль недоступна в режиме вызова: в матрице ее цепочка для этого режима объявлена пустой. Модель не вызывалась.
    /// </summary>
    RoleUnavailable,

    /// <summary>
    /// Ответ по схеме (<see cref="ModelAsk.Schema"/>) не прошел проверку и после повтора с замечанием; перечень нарушений —
    /// в <see cref="LlmAnswer.Structured"/>. Другая ячейка цепочки может ответить верно; сбоем ячейки для выключения это
    /// не считается: модель исправна для других схем.
    /// </summary>
    SchemaViolation,

    /// <summary>
    /// Вид задачи (<see cref="ModelAsk.TaskKind"/>) не объявлен в книге моделей, хотя перечень видов (<c>taskKinds</c>) в
    /// ней есть: опечатка или вид, которого книга не знает. Модель не вызывалась; повтор не поможет.
    /// </summary>
    UndeclaredTaskKind,
}
