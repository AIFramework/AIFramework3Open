using System.Text.Json;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Tools;
using Xunit;

namespace AI.Agents.Contracts.Tests;

/// <summary>
/// Автомат ответа по схеме: вызов → проверка → верно | один повтор с замечанием → верно | SchemaViolation. Синтетика:
/// схема В из набора SchemaCases.
/// </summary>
public sealed class SchemaCallTests
{
    private const string Schema = """{"type":"object","required":["topic","style"],"additionalProperties":false,"properties":{"topic":{"type":"string","minLength":1,"maxLength":200},"style":{"anyOf":[{"type":"string","minLength":1,"maxLength":200},{"type":"null"}]}}}""";
    private const string Valid = """{"topic":"космос","style":null}""";

    private static readonly ModelAsk Ask = new()
    {
        Role = ModelRole.Decide,
        Messages = [new ModelMessage { Role = MessageRole.User, Parts = [new MessagePart.Text { Content = "Тема и стиль", Origin = new Origin { Kind = OriginKind.Trusted } }] }],
        ToolMode = ToolMode.None,
        Schema = Json(Schema),
        SchemaName = "topic",
    };

    [Fact]
    public async Task Valid_FirstTime_IsOk_WithExactlyTheValue()
    {
        var port = new ScriptedPort(Text("<think>x</think>```json\n" + Valid + "\n```"));

        LlmAnswer answer = await SchemaCall.AskAsync(port, Ask, SchemaDelivery.NativeSchema);

        Assert.Equal(LlmStatus.Ok, answer.Status);
        Assert.Equal(Valid, answer.Text);
        Assert.False(answer.Structured!.Retried);
        Assert.Null(answer.Structured.Issues);
        Assert.Equal(("topic", SchemaDelivery.NativeSchema), (answer.Structured.SchemaName, answer.Structured.Delivery));
        Assert.Equal(SchemaDelivery.NativeSchema, Assert.Single(port.Asks).Delivery);
    }

    [Fact]
    public async Task Invalid_ThenValid_RetriesOnce_WithRemark_SameDelivery()
    {
        var port = new ScriptedPort(Text("""{"topic":""}"""), Text(Valid));

        LlmAnswer answer = await SchemaCall.AskAsync(port, Ask, SchemaDelivery.NativeSchema);

        Assert.Equal(LlmStatus.Ok, answer.Status);
        Assert.True(answer.Structured!.Retried);
        Assert.Equal(2, port.Asks.Count);
        ModelMessage[] added = [.. port.Asks[1].Messages.Skip(Ask.Messages.Count)];
        Assert.Equal([MessageRole.Assistant, MessageRole.User], added.Select(m => m.Role));
        string remark = ((MessagePart.Text)added[1].Parts![0]).Content;
        Assert.Contains("поле $.topic", remark, StringComparison.Ordinal);
        Assert.Contains("поле $.style", remark, StringComparison.Ordinal);
        Assert.Equal(4, answer.Usage!.InputTokens);
    }

    [Fact]
    public async Task InvalidTwice_IsSchemaViolation_WithIssuesOfTheLastAnswer()
    {
        var port = new ScriptedPort(Text("не json"), Text("""{"topic":"x","style":"","extra":1}"""));

        LlmAnswer answer = await SchemaCall.AskAsync(port, Ask, SchemaDelivery.Text);

        Assert.Equal((LlmStatus.Failed, LlmFailure.SchemaViolation), (answer.Status, answer.Failure));
        Assert.Null(answer.Text);
        Assert.Contains(answer.Structured!.Issues!, i => i.Path == "$.extra" && i.Keyword == "additionalProperties");
        Assert.Contains(answer.Structured.Issues!, i => i.Path == "$.style" && i.Keyword == "anyOf");
        Assert.Contains("$.extra", answer.FailureDetail, StringComparison.Ordinal);
        Assert.Equal(LlmFailureTexts.For(LlmFailure.SchemaViolation, null), answer.FailureText);
        Assert.Equal(2, port.Asks.Count);
    }

    [Theory]
    [InlineData(LlmStatus.Truncated)]
    [InlineData(LlmStatus.Empty)]
    public async Task TruncatedOrEmpty_NoRetry_NoValue(LlmStatus status)
    {
        var port = new ScriptedPort(new LlmAnswer { Status = status, Text = """{"topic":"обр""" });

        LlmAnswer answer = await SchemaCall.AskAsync(port, Ask, SchemaDelivery.NativeSchema);

        Assert.Equal(status, answer.Status);
        Assert.Single(port.Asks);
        Assert.Equal(status == LlmStatus.Truncated ? null : """{"topic":"обр""", answer.Text);
        Assert.NotNull(answer.Structured);
    }

    [Fact]
    public async Task ProviderRejectsNativeSchema_IsItsRefusal_NoOtherDelivery()
    {
        var port = new ScriptedPort(new LlmAnswer { Status = LlmStatus.Failed, Failure = LlmFailure.ProviderRefusal, FailureText = "400: schema keyword not supported" });

        LlmAnswer answer = await SchemaCall.AskAsync(port, Ask, SchemaDelivery.NativeSchema);

        Assert.Equal(LlmFailure.ProviderRefusal, answer.Failure);
        Assert.Equal(SchemaDelivery.NativeSchema, Assert.Single(port.Asks).Delivery);
    }

    /// <summary>Три способа на одном ответе модели дают один и тот же текст значения.</summary>
    [Fact]
    public async Task ThreeDeliveries_SameValue_SameText()
    {
        LlmAnswer native = await SchemaCall.AskAsync(new ScriptedPort(Text(Valid)), Ask, SchemaDelivery.NativeSchema);
        LlmAnswer text = await SchemaCall.AskAsync(new ScriptedPort(Text("Ответ: " + Valid)), Ask, SchemaDelivery.Text);
        var toolPort = new ScriptedPort(new LlmAnswer
        {
            Status = LlmStatus.Ok,
            ToolCalls = [new ToolCall { Id = "c1", Name = SchemaCall.ToolName, Arguments = Json(Valid) }],
        });
        LlmAnswer tool = await SchemaCall.AskAsync(toolPort, Ask, SchemaDelivery.ToolCall);

        Assert.Equal(Valid, native.Text);
        Assert.Equal(Valid, text.Text);
        Assert.Equal(Valid, tool.Text);
        Assert.Null(tool.ToolCalls);
        ModelAsk sent = Assert.Single(toolPort.Asks);
        Assert.Null(sent.Schema);
        Assert.Equal((ToolMode.Named, SchemaCall.ToolName), (sent.ToolMode, sent.ToolName));
        Assert.Equal(SchemaCall.ToolName, Assert.Single(sent.Tools!).Name);
    }

    [Fact]
    public async Task TextDelivery_PutsSchemaIntoSystemPart_AndSendsNoSchema()
    {
        var port = new ScriptedPort(Text(Valid));

        await SchemaCall.AskAsync(port, Ask, SchemaDelivery.Text);

        ModelAsk sent = Assert.Single(port.Asks);
        Assert.Null(sent.Schema);
        Assert.Equal(MessageRole.System, sent.Messages[0].Role);
        Assert.Contains("\"topic\"", ((MessagePart.Text)sent.Messages[0].Parts![0]).Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BadInput_IsCallerError()
    {
        var port = new ScriptedPort();

        await Assert.ThrowsAsync<ArgumentException>(() => SchemaCall.AskAsync(port, Ask with { Schema = null }, SchemaDelivery.NativeSchema));
        await Assert.ThrowsAsync<ArgumentException>(() => SchemaCall.AskAsync(port, Ask with { Schema = Json("""{"pattern":"a"}""") }, SchemaDelivery.NativeSchema));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => SchemaCall.AskAsync(port, Ask, SchemaDelivery.Unknown));
        Assert.Empty(port.Asks);
    }

    private static LlmAnswer Text(string text) => new()
    {
        Status = LlmStatus.Ok,
        Text = text,
        Usage = new ModelUsage { InputTokens = 2, OutputTokens = 1 },
    };

    private static JsonElement Json(string text)
    {
        using JsonDocument document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Порт с итогами по очереди; запоминает запросы.</summary>
    private sealed class ScriptedPort(params LlmAnswer[] answers) : IModelPort
    {
        private readonly Queue<LlmAnswer> _answers = new(answers);

        public List<ModelAsk> Asks { get; } = [];

        public Task<LlmAnswer> AskAsync(ModelAsk ask, CancellationToken cancellationToken = default)
        {
            Asks.Add(ask);
            return Task.FromResult(_answers.Dequeue());
        }

        public ModelCapabilities Describe(ModelRole role) => throw new NotSupportedException();
    }
}
