using System.Net;
using System.Text.Json;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Tools;
using AI.LLM.Clients.Base;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Core.Models.Common.Messages.Content;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Core.Models.Common.Responses;
using AI.LLM.Core.Models.Common.ToolCalling;
using ContractToolCall = AI.Agents.Contracts.Tools.ToolCall;
using LlmToolCall = AI.LLM.Core.Models.Common.ToolCalling.ToolCall;

namespace AI.Agents.Interop.Models;

// Часть ModelTranslation: запрос старой формы в контракт и итог контракта в ответ старой формы.
public static partial class ModelTranslation
{
    // ------------------------------------------------------------------
    // Запрос: старая форма → контракт
    // ------------------------------------------------------------------

    /// <summary>Запрос старой формы в запрос контракта.</summary>
    /// <param name="messages">Сообщения.</param>
    /// <param name="settings">Настройки; <see langword="null"/>: без инструментов и формата.</param>
    /// <param name="role">Роль модели в порте.</param>
    /// <param name="lost">Куда сложить ключи непереведенных полей (температура, рассуждение и прочее); <see langword="null"/>: не собирать.</param>
    /// <returns>Запрос: инструменты из <c>Tools</c>, режим из <c>ToolChoice</c>, схема из <c>ResponseFormat</c>, предел токенов.</returns>
    /// <exception cref="ArgumentException">Имя инструмента не подходит под <see cref="ToolSpec.NamePattern"/>; роль не задана.</exception>
    /// <exception cref="NotSupportedException">Роль сообщения или часть содержимого, которых нет в контракте.</exception>
    public static ModelAsk ToAsk(
        IEnumerable<LLMMessage> messages, GenerateSettings? settings, ModelRole role, ICollection<string>? lost = null)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (role.Name == null)
            throw new ArgumentException("Роль модели не задана (default(ModelRole)).", nameof(role));

        IReadOnlyList<ToolSpec>? tools = settings?.Tools is { Count: > 0 } definitions
            ? [.. definitions.Select(ToSpec)]
            : null;

        ToolMode mode;
        string? toolName = null;
        switch (settings?.ToolChoice)
        {
            case null:
                mode = tools == null ? ToolMode.None : ToolMode.Auto;
                break;
            case { IsStringMode: false } named:
                mode = ToolMode.Named;
                toolName = named.FunctionName;
                break;
            case { Mode: "auto" }:
                mode = ToolMode.Auto;
                break;
            case { Mode: "none" }:
                mode = ToolMode.None;
                break;
            case { Mode: "required" }:
                mode = ToolMode.Required;
                break;
            case { } other:
                throw new NotSupportedException($"Выбор инструмента «{other.Mode}» в контракте не выражается.");
        }

        JsonElement? schema = null;
        string? schemaName = null;
        switch (settings?.ResponseFormat)
        {
            case null:
                break;
            case { Type: "json_schema", JsonSchema: { } definition }:
                schema = definition.Schema.Clone();
                schemaName = definition.Name == SchemaName ? null : definition.Name; // «response» — имя по умолчанию прямого перевода

                if (definition.Strict == false)
                    lost?.Add("JsonSchemaDefinition.Strict");
                break;
            default:
                lost?.Add("GenerateSettings.ResponseFormat");
                break;
        }

        if (settings != null && lost != null)
            CollectLostSettings(settings, lost);

        return new ModelAsk
        {
            Temperature = settings?.Temperature,
            Reasoning = ReasoningOf(settings),
            Role = role,
            Messages = [.. messages.Select(m => ToModelMessage(m, lost))],
            ToolMode = mode,
            Tools = tools,
            ToolName = toolName,
            Schema = schema,
            SchemaName = schemaName,
            MaxTokens = settings?.MaxTokens,
        };
    }

    /// <summary>Роль старой формы в роль контракта.</summary>
    /// <param name="role">Роль.</param>
    /// <returns>Роль контракта.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Значение вне перечисления.</exception>
    [Obsolete("Перевод для перехода с Roles; уходит вместе с Roles в 5.0.")]
    public static MessageRole ToMessageRole(this Roles role) => role switch
    {
        Roles.System => MessageRole.System,
        Roles.User => MessageRole.User,
        Roles.Assistant => MessageRole.Assistant,
        Roles.Tool => MessageRole.Tool,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Роль вне перечисления Roles."),
    };

    /// <summary>Кадр потока старой формы в кадры контракта: размышление, затем текст; пустое не переводится.</summary>
    /// <param name="chunk">Кадр.</param>
    /// <returns>Ноль, один или два кадра.</returns>
    public static IEnumerable<LlmChunk> ToChunks(this LLMStreamChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        if (!string.IsNullOrEmpty(chunk.Reasoning))
            yield return new LlmChunk.Reasoning { Chunk = chunk.Reasoning };
        if (!string.IsNullOrEmpty(chunk.Content))
            yield return new LlmChunk.Text { Chunk = chunk.Content };
    }

    /// <summary>Кадр контракта в кадр потока старой формы.</summary>
    /// <param name="chunk">Кадр.</param>
    /// <returns>Кадр; <see langword="null"/> для итогового кадра — старая форма отдает итог ответом, а не кадром.</returns>
    public static LLMStreamChunk? ToStreamChunk(this LlmChunk chunk) => chunk switch
    {
        LlmChunk.Text text => new LLMStreamChunk { Content = text.Chunk },
        LlmChunk.Reasoning reasoning => new LLMStreamChunk { Reasoning = reasoning.Chunk },
        _ => null,
    };

    /// <summary>Сообщение старой формы в сообщение контракта.</summary>
    /// <param name="message">Сообщение старой формы.</param>
    /// <param name="lost">Куда сложить ключи непереведенных полей; <see langword="null"/>: не собирать.</param>
    /// <returns>
    /// Сообщение контракта. Происхождение каждой части — <see cref="OriginKind.Unknown"/>: старая форма его не знает,
    /// а доверенным такой текст контракт не считает. Метка кэша на любой текстовой части — <see cref="ModelMessage.Cache"/>.
    /// </returns>
    /// <exception cref="NotSupportedException">Роль, кроме system, user, assistant и tool; содержимое неизвестного вида.</exception>
    public static ModelMessage ToModelMessage(this LLMMessage message, ICollection<string>? lost = null)
    {
        ArgumentNullException.ThrowIfNull(message);

        MessageRole role = message.Role?.ToLowerInvariant() switch
        {
            LLMMessage.SystemRole => MessageRole.System,
            LLMMessage.UserRole => MessageRole.User,
            LLMMessage.AssistantRole => MessageRole.Assistant,
            LLMMessage.ToolRole => MessageRole.Tool,
            _ => throw new NotSupportedException($"Роль сообщения «{message.Role}» в контракте не выражается."),
        };

        bool cache = false;
        IReadOnlyList<MessagePart>? parts = message.Content switch
        {
            null => null,
            string text => [new MessagePart.Text { Content = text, Origin = UnknownOrigin }],
            MessageContent items => [.. items.Select(item => ToPart(item, ref cache))],
            var other => throw new NotSupportedException($"Содержимое сообщения вида {other.GetType().Name} в контракте не выражается."),
        };

        if (lost != null)
        {
            if (message.Images is { Count: > 0 }) lost.Add("LLMMessage.Images");
            if (!string.IsNullOrEmpty(message.Refusal)) lost.Add("LLMMessage.Refusal");
            if (!string.IsNullOrEmpty(message.Reasoning)) lost.Add("LLMMessage.Reasoning");
            if (!string.IsNullOrEmpty(message.Name)) lost.Add("LLMMessage.Name");
        }

        return new ModelMessage
        {
            Role = role,
            Parts = parts,
            ToolCalls = message.ToolCalls is { Count: > 0 } calls ? [.. calls.Select(c => ToToolCall(c, lost))] : null,
            ToolCallId = message.ToolCallId,
            Cache = cache,
        };
    }

    /// <summary>Определение функции старой формы в описание инструмента контракта.</summary>
    /// <param name="definition">Определение.</param>
    /// <returns>
    /// Описание с <see cref="ToolAction.Unknown"/>: модели вид действия не нужен, а исполняет инструменты не порт.
    /// Без схемы параметров — пустая схема объекта.
    /// </returns>
    /// <exception cref="ArgumentException">Нет функции или имени; имя не подходит под <see cref="ToolSpec.NamePattern"/>; схема не объект.</exception>
    public static ToolSpec ToSpec(this ToolDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        FunctionDefinition function = definition.Function
            ?? throw new ArgumentException("У определения инструмента нет функции.", nameof(definition));

        JsonElement parameters = function.Parameters is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } given
            ? given.Clone()
            : JsonDocument.Parse(NoParametersSchema).RootElement.Clone();

        return new ToolSpec
        {
            Name = function.Name ?? throw new ArgumentException("У функции нет имени.", nameof(definition)),
            Description = function.Description ?? "",
            Parameters = parameters,
            Action = ToolAction.Unknown,
        };
    }

    // ------------------------------------------------------------------
    // Ответ: контракт → старая форма
    // ------------------------------------------------------------------

    /// <summary>Итог контракта в ответ старой формы.</summary>
    /// <param name="answer">Итог порта.</param>
    /// <returns>
    /// Ответ с одним вариантом: <c>finish_reason</c> <c>length</c> для <see cref="LlmStatus.Truncated"/>,
    /// <c>tool_calls</c> при вызовах, иначе <c>stop</c>. Текста нет — пустая строка, как у старого клиента.
    /// </returns>
    /// <exception cref="LlmRequestException">Итог <see cref="LlmStatus.Empty"/> или <see cref="LlmStatus.Failed"/>, см. <see cref="ToException(LlmAnswer)"/>.</exception>
    /// <exception cref="InvalidOperationException">Итог <see cref="LlmStatus.Unknown"/>.</exception>
    public static ChatCompletionsResponse ToResponse(this LlmAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (answer.ToException() is { } error)
            throw error;

        List<LlmToolCall>? calls = answer.ToolCalls is { Count: > 0 } given ? [.. given.Select(ToLlmToolCall)] : null;

        return new ChatCompletionsResponse
        {
            Model = answer.Model,
            Choices =
            [
                new Choice
                {
                    Message = new LLMMessage
                    {
                        Role = LLMMessage.AssistantRole,
                        Content = answer.Text ?? "",
                        Reasoning = answer.Reasoning,
                        ToolCalls = calls,
                    },
                    FinishReason = answer.Status == LlmStatus.Truncated ? "length" : calls != null ? "tool_calls" : "stop",
                },
            ],
            Usage = answer.Usage.ToLlmUsage(),
        };
    }

    /// <summary>Исключение старой формы, которым сообщается итог без ответа.</summary>
    /// <param name="answer">Итог порта.</param>
    /// <returns>
    /// <see langword="null"/> для <see cref="LlmStatus.Ok"/> и <see cref="LlmStatus.Truncated"/>.
    /// <see cref="LlmStatus.Empty"/> — <c>LlmRequestException.NoResponse(EmptyModelAnswerException)</c>, как у
    /// <c>ChatLLMApi</c> (<c>IsEmptyAnswer</c>). <see cref="LlmStatus.Failed"/> — <c>LlmRequestException</c> с
    /// исключением из таблицы кодов <see cref="FailureRows"/>, код контракта едет в <c>Data[</c><see cref="FailureKey"/><c>]</c>,
    /// и <see cref="FailureOf(Exception)"/> вернет его же. <see cref="LlmStatus.Unknown"/> — <see cref="InvalidOperationException"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">Код сбоя, которого нет в таблице (новое значение без строки).</exception>
    public static Exception? ToException(this LlmAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        switch (answer.Status)
        {
            case LlmStatus.Ok or LlmStatus.Truncated:
                return null;
            case LlmStatus.Empty:
                return LlmRequestException.NoResponse(new EmptyModelAnswerException());
            case LlmStatus.Failed:
                LlmFailure failure = answer.Failure ?? LlmFailure.Unknown;
                LlmRequestException error;
                if (failure == LlmFailure.Unknown)
                    error = Refused(HttpStatusCode.InternalServerError, "сбой порта модели (код не задан)", answer); // кода нет: прочий сбой
                else if (FailureRows.TryGetValue(failure, out Func<LlmAnswer, LlmRequestException>? row))
                    (error = row(answer)).Data[FailureKey] = failure;
                else
                    throw new ArgumentOutOfRangeException(nameof(answer), failure, "Кода сбоя нет в таблице перевода ModelTranslation.FailureRows.");
                if (answer.FailureDetail != null)
                    error.Data[DetailKey] = answer.FailureDetail; // служебное: в текст исключения не идет
                return error;
            default:
                return new InvalidOperationException($"Порт модели вернул итог без статуса ({answer.Status}).");
        }
    }

    /// <summary>Ключ <see cref="Exception.Data"/>: код сбоя контракта, переживший перевод в исключение старой формы.</summary>
    public const string FailureKey = "LlmFailure";

    /// <summary>
    /// Ключ <see cref="Exception.Data"/>: служебный текст сбоя (<see cref="LlmAnswer.FailureDetail"/>). Текст исключения
    /// несет только показной <see cref="LlmAnswer.FailureText"/>.
    /// </summary>
    public const string DetailKey = "LlmFailureDetail";

    /// <summary>
    /// Код сбоя контракта → исключение старой формы: условный код HTTP (его различают старые вызывающие и
    /// <c>RetryPolicy</c>) или «без ответа». Отказы без вызова модели и без пользы от повтора (режим, роль, схема) — без
    /// HTTP и не повторяются. Новый код — новая строка; запасной ветки «прочее → 500» нет.
    /// </summary>
    private static readonly Dictionary<LlmFailure, Func<LlmAnswer, LlmRequestException>> FailureRows = new()
    {
        [LlmFailure.ContextOverflow] = a => Refused(HttpStatusCode.BadRequest, "context_length_exceeded: запрос не помещается в окно модели", a),
        [LlmFailure.RateLimit] = a => Refused(HttpStatusCode.TooManyRequests, "превышен предел частоты запросов", a),
        [LlmFailure.Access] = a => Refused(HttpStatusCode.Forbidden, "нет доступа: ключ, права или баланс", a),
        [LlmFailure.ProviderRefusal] = a => Refused(HttpStatusCode.BadRequest, "провайдер отклонил запрос", a),
        [LlmFailure.Network] = a => LlmRequestException.NoResponse(new HttpRequestException(WithText("порт модели: сбой сети", a))),
        [LlmFailure.Cancelled] = a => LlmRequestException.NoResponse(new OperationCanceledException(WithText("порт модели: запрос отменен не вызывающим", a))),
        [LlmFailure.Stalled] = a => LlmRequestException.NoResponse(new TimeoutException(WithText("порт модели: модель замолчала", a))),
        [LlmFailure.Other] = a => Refused(HttpStatusCode.InternalServerError, "сбой порта модели", a),
        [LlmFailure.InvalidOutput] = a => Refused(HttpStatusCode.InternalServerError, "ответ не того вида", a),
        [LlmFailure.UnknownMode] = a => LlmRequestException.NotRetryable(WithText("порт модели: режима нет в матрице, модель не вызывалась", a)),
        [LlmFailure.RoleUnavailable] = a => LlmRequestException.NotRetryable(WithText("порт модели: роль недоступна в режиме, модель не вызывалась", a)),
        [LlmFailure.UndeclaredTaskKind] = a => LlmRequestException.NotRetryable(WithText("порт модели: вид задачи не объявлен в книге, модель не вызывалась", a)),
        [LlmFailure.SchemaViolation] = a => LlmRequestException.NotRetryable(WithText("порт модели: ответ не подошел схеме и после повтора", a)),
    };

    /// <summary>Расход контракта в расход старой формы.</summary>
    /// <param name="usage">Расход порта.</param>
    /// <returns>
    /// Расход; <see langword="null"/> — пустой (нули), как у старого клиента, когда провайдер ничего не сообщил.
    /// Стоимость кладется числом JSON, как приходит от провайдера: так ее читает <c>CostExtractor</c>.
    /// </returns>
    public static Usage ToLlmUsage(this ModelUsage? usage)
    {
        if (usage == null)
            return new Usage();

        int input = Clamp(usage.InputTokens);
        int output = Clamp(usage.OutputTokens);

        return new Usage
        {
            PromptTokens = input,
            CompletionTokens = output,
            TotalTokens = Clamp((long)input + output),
            CachedTokens = Clamp(usage.CachedInputTokens ?? 0),
            ReasoningTokens = Clamp(usage.ReasoningTokens ?? 0),
            Cost = usage.Cost is decimal cost ? JsonSerializer.SerializeToElement(cost) : null,
        };
    }
}
