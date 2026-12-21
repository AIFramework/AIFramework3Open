using System.Text.Json;
using AI.Agents.Contracts.Tools;

namespace AI.Agents.Contracts.Models;

/// <summary>
/// Автомат ответа по схеме — одна функция для всех портов: вызов → проверка → верно | один повтор с точным
/// замечанием → верно | отказ <see cref="LlmFailure.SchemaViolation"/> с перечнем нарушений.
/// </summary>
/// <remarks>
/// <para>
/// Запускает тот, кто выбирает способ выдачи: маршрутизатор матрицы — на каждую ячейку со способом ячейки, порт без
/// матрицы — со способом <see cref="SchemaDelivery.NativeSchema"/>. Внутренний порт получает запрос с заданным
/// <see cref="ModelAsk.Delivery"/> и только передает его, не проверяя.
/// </para>
/// <para>
/// Итог <see cref="LlmStatus.Ok"/> несет в <see cref="LlmAnswer.Text"/> ровно JSON значения, прошедшего проверку.
/// Обрыв по длине (<see cref="LlmStatus.Truncated"/>), пустой ответ и сбой провайдера возвращаются как пришли, без
/// повтора и без значения. Родной режим, отвергнутый провайдером, — его сбой (обычно
/// <see cref="LlmFailure.ProviderRefusal"/>), без тихого перехода на другой способ: способ меняется в книге.
/// </para>
/// </remarks>
public static class SchemaCall
{
    /// <summary>Имя инструмента ответа при <see cref="SchemaDelivery.ToolCall"/>.</summary>
    public const string ToolName = "respond";

    private const int RemarkIssues = 20;

    private sealed record Way(Func<ModelAsk, ModelAsk> Request, Func<LlmAnswer, (IReadOnlyList<JsonElement> Candidates, string? Said)> Read);

    /// <summary>Способы выдачи: как изменить запрос и откуда взять кандидатов ответа. Новый способ — новая строка.</summary>
    private static readonly Dictionary<SchemaDelivery, Way> Ways = new()
    {
        [SchemaDelivery.NativeSchema] = new(
            ask => ask with { Delivery = SchemaDelivery.NativeSchema },
            answer => (JsonCandidates.Extract(answer.Text), answer.Text)),
        [SchemaDelivery.ToolCall] = new(
            ask => ask with
            {
                Schema = null,
                Delivery = SchemaDelivery.ToolCall,
                Tools = [.. ask.Tools ?? [], RespondTool(ask)],
                ToolMode = ToolMode.Named,
                ToolName = ToolName,
            },
            ReadToolCall),
        [SchemaDelivery.Text] = new(
            ask => ask with
            {
                Schema = null,
                Delivery = SchemaDelivery.Text,
                Messages = [Say(MessageRole.System, "Ответь одним значением JSON, верным по этой JSON Schema, без пояснений:\n" + ask.Schema!.Value.GetRawText()), .. ask.Messages],
            },
            answer => (JsonCandidates.Extract(answer.Text), answer.Text)),
    };

    /// <summary>Ответ по схеме через порт.</summary>
    /// <param name="port">Порт одной ячейки (или порт без матрицы).</param>
    /// <param name="ask">Запрос; <see cref="ModelAsk.Schema"/> обязательна.</param>
    /// <param name="delivery">Способ выдачи.</param>
    /// <param name="cancellationToken">Отмена.</param>
    /// <returns>
    /// Итог: <see cref="LlmStatus.Ok"/> с проверенным JSON; <see cref="LlmFailure.SchemaViolation"/> с перечнем в
    /// <see cref="StructuredOutcome.Issues"/>; иначе итог порта как есть. Расход — по всем попыткам,
    /// <see cref="LlmAnswer.Structured"/> заполнен всегда.
    /// </returns>
    /// <exception cref="ArgumentException">Схемы нет или она не загружается (<see cref="ResponseSchema.Load"/>).</exception>
    /// <exception cref="ArgumentOutOfRangeException">Способ не задан или незнаком.</exception>
    public static async Task<LlmAnswer> AskAsync(IModelPort port, ModelAsk ask, SchemaDelivery delivery, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(port);
        ArgumentNullException.ThrowIfNull(ask);
        if (ask.Schema is not { } raw)
            throw new ArgumentException("Запрос без схемы: SchemaCall отвечает только по схеме.", nameof(ask));
        ResponseSchema schema = ResponseSchema.Load(raw, ask.SchemaName);
        Way way = Ways.TryGetValue(delivery, out Way? found)
            ? found
            : throw new ArgumentOutOfRangeException(nameof(delivery), delivery, "Способ выдачи ответа по схеме не задан или незнаком.");

        ModelAsk request = way.Request(ask);
        ModelUsage? spent = null;
        for (int attempt = 1; ; attempt++)
        {
            LlmAnswer answer = await port.AskAsync(request, cancellationToken).ConfigureAwait(false);
            spent = ModelUsage.Sum(spent, answer.Usage);
            var outcome = new StructuredOutcome { SchemaName = ask.SchemaName, Delivery = delivery, Retried = attempt > 1 };
            if (answer.Status != LlmStatus.Ok)
                return answer with
                {
                    Text = answer.Status == LlmStatus.Truncated ? null : answer.Text,
                    ToolCalls = answer.Status == LlmStatus.Truncated ? null : answer.ToolCalls,
                    Usage = spent,
                    Structured = outcome,
                };

            (IReadOnlyList<JsonElement> candidates, string? said) = way.Read(answer);
            (JsonElement? value, IReadOnlyList<SchemaIssue> issues) = Pick(candidates, schema);
            if (value is { } valid)
                return answer with { Text = valid.GetRawText(), ToolCalls = null, Usage = spent, Structured = outcome };
            if (attempt == 2)
                return answer with
                {
                    Status = LlmStatus.Failed,
                    Failure = LlmFailure.SchemaViolation,
                    FailureText = LlmFailureTexts.For(LlmFailure.SchemaViolation, answer.Shown),
                    FailureDetail = "ответ не подошел схеме: " + string.Join("; ", issues.Take(3)),
                    Text = null,
                    ToolCalls = null,
                    Usage = spent,
                    Structured = outcome with { Issues = issues },
                };

            request = request with { Messages = [.. request.Messages, Say(MessageRole.Assistant, said ?? ""), Say(MessageRole.User, Remark(issues))] };
        }
    }

    /// <summary>Первый кандидат без нарушений; иначе нарушения первого кандидата, а без кандидатов — «нет JSON».</summary>
    private static (JsonElement? Value, IReadOnlyList<SchemaIssue> Issues) Pick(IReadOnlyList<JsonElement> candidates, ResponseSchema schema)
    {
        IReadOnlyList<SchemaIssue>? first = null;
        foreach (JsonElement candidate in candidates)
        {
            IReadOnlyList<SchemaIssue> issues = schema.Check(candidate);
            if (issues.Count == 0)
                return (candidate, issues);
            first ??= issues;
        }

        return (null, first ?? [new SchemaIssue { Path = "$", Keyword = "json", Expected = "одно значение JSON", Actual = "в ответе нет JSON" }]);
    }

    private static (IReadOnlyList<JsonElement>, string?) ReadToolCall(LlmAnswer answer)
    {
        ToolCall? call = answer.ToolCalls?.FirstOrDefault(c => c.Name == ToolName);
        if (call == null)
            return ([], answer.Text);
        JsonElement arguments = call.Arguments;
        return arguments.ValueKind == JsonValueKind.String
            ? (JsonCandidates.Extract(arguments.GetString()), arguments.GetString())
            : ([arguments], arguments.GetRawText());
    }

    private static string Remark(IReadOnlyList<SchemaIssue> issues) =>
        "Ответ не подошел схеме:\n" + string.Join("\n", issues.Take(RemarkIssues).Select(i => "- " + i)) +
        "\nВерни исправленный ответ целиком, одним значением JSON по схеме.";

    private static ToolSpec RespondTool(ModelAsk ask) => new()
    {
        Name = ToolName,
        Description = "Ответ по схеме" + (ask.SchemaName == null ? "" : " " + ask.SchemaName) + ": параметры вызова — это и есть ответ.",
        Parameters = ask.Schema!.Value,
        Action = ToolAction.Compute,
    };

    private static ModelMessage Say(MessageRole role, string text) => new()
    {
        Role = role,
        Parts = [new MessagePart.Text { Content = text, Origin = new Origin { Kind = OriginKind.Trusted } }],
    };
}
