using System.Text.Json;
using System.Text.Json.Nodes;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Contracts.Tools;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Ответ по схеме через матрицу (решение В4): на ячейку не больше двух вызовов, после SchemaViolation — следующая
/// ячейка, цепочка кончилась — SchemaViolation с перечнем последней ячейки; нарушение схемы сбоем ячейки не считается.
/// Способ выдачи — поле ячейки schemaDelivery, без поля — родной режим (В5). Цепочка answer/personal: alpha → beta → local.
/// </summary>
public sealed class MatrixSchemaTests
{
    private const string Valid = """{"topic":"космос"}""";
    private const string Wrong = """{"topic":""}""";

    private readonly CellPorts _cells = new();
    private readonly ManualClock _clock = new();
    private readonly ReportsState _state;

    public MatrixSchemaTests() => _state = new ReportsState(new InMemoryCellStateStore(_clock));

    private static ModelAsk Ask() => new()
    {
        Role = new ModelRole("answer"),
        Mode = "personal",
        Messages = [ModelKit.Text(MessageRole.User, "тема")],
        ToolMode = ToolMode.None,
        Schema = Json("""{"type":"object","required":["topic"],"properties":{"topic":{"type":"string","minLength":1}}}"""),
    };

    private IModelPort Port(string? book = null) =>
        ModelPort.Routed(ModelMatrix.Load(book ?? ModeKit.Json), _cells.Recording, new RoutingOptions { Time = _clock, State = _state });

    [Fact]
    public async Task FirstCellWrongTwice_SecondCellRight_IsOk()
    {
        _cells.Answer("m-chat@alpha", Text(Wrong)).Answer("m-chat@beta", Text(Valid));

        LlmAnswer answer = await Port().AskAsync(Ask());

        Assert.Equal(LlmStatus.Ok, answer.Status);
        Assert.Equal(Valid, answer.Text);
        Assert.Equal("m-chat@beta", answer.Routing!.Cell);
        Assert.Equal(["m-chat@alpha", "m-chat@alpha", "m-chat@beta"], _cells.Calls);
        Assert.False(answer.Structured!.Retried);
    }

    [Fact]
    public async Task AllCellsWrong_IsSchemaViolation_WithIssuesOfTheLastCell()
    {
        _cells.Answer("m-chat@alpha", Text(Wrong)).Answer("m-chat@beta", Text(Wrong)).Answer("m-chat@local", Text("""{"other":1}"""));

        LlmAnswer answer = await Port().AskAsync(Ask());

        Assert.Equal((LlmStatus.Failed, LlmFailure.SchemaViolation), (answer.Status, answer.Failure));
        Assert.Equal("m-chat@local", answer.Routing!.Cell);
        Assert.Equal(6, _cells.Calls.Count);
        Assert.Equal(("$.topic", "required"), (Assert.Single(answer.Structured!.Issues!).Path, answer.Structured.Issues![0].Keyword));
        Assert.Equal(6 * 3, answer.Usage!.InputTokens + answer.Usage.OutputTokens);
    }

    [Fact]
    public async Task ExactChainOfOneCell_IsRefusalAtOnce()
    {
        string book = ModeKit.With(aif => aif["chains"]!["answer"]!["work"] = new JsonArray("m-judge"));
        _cells.Answer("m-judge@beta", Text(Wrong));

        LlmAnswer answer = await Port(book).AskAsync(Ask() with { Mode = "work" });

        Assert.Equal(LlmFailure.SchemaViolation, answer.Failure);
        Assert.Equal(["m-judge@beta", "m-judge@beta"], _cells.Calls);
    }

    [Fact]
    public async Task SchemaViolations_InARow_CellStaysAvailable_NoFailureReported()
    {
        _cells.Answer("m-chat@alpha", Text(Wrong)).Answer("m-chat@beta", Text(Valid));
        ModelMatrix matrix = ModelMatrix.Load(ModeKit.Json);
        IModelPort port = ModelPort.Routed(matrix, _cells.Recording, new RoutingOptions { Time = _clock, State = _state });

        for (int i = 0; i < 5; i++)
            Assert.Equal(LlmStatus.Ok, (await port.AskAsync(Ask())).Status);

        // Выключение у alpha — после 3 сбоев подряд; 5 нарушений схемы его не включили, alpha звали каждый раз.
        Assert.DoesNotContain(_state.Reports, r => r.Cell == "m-chat@alpha");
        Assert.All(_state.Reports, r => Assert.Null(r.Failure));
        Assert.Equal(10, _cells.Calls.Count(c => c == "m-chat@alpha"));
        Assert.True((await _state.GetAsync(matrix.CellsOf("m-chat")[0], default)).Available);
    }

    [Fact]
    public async Task CellDelivery_FromTheBook_ToolCall_And_NoFieldIsNative()
    {
        string book = ModeKit.With(aif => aif["models"]!["m-chat"]!["cells"]![0]!["schemaDelivery"] = "tool_call");
        _cells.Answer("m-chat@alpha", new LlmAnswer
        {
            Status = LlmStatus.Ok,
            ToolCalls = [new ToolCall { Id = "c1", Name = SchemaCall.ToolName, Arguments = Json(Valid) }],
        });

        LlmAnswer answer = await Port(book).AskAsync(Ask());

        Assert.Equal((Valid, SchemaDelivery.ToolCall), (answer.Text, answer.Structured!.Delivery));
        ModelAsk sent = Assert.Single(_cells["m-chat@alpha"].Asks);
        Assert.Null(sent.Schema);
        Assert.Equal(SchemaDelivery.ToolCall, sent.Delivery);

        Assert.Equal(SchemaDelivery.NativeSchema, ModelMatrix.Load(ModeKit.Json).CellsOf("m-chat")[1].SchemaDelivery);
    }

    [Fact]
    public void UnknownDelivery_InTheBook_IsLoadError()
    {
        string book = ModeKit.With(aif => aif["models"]!["m-chat"]!["cells"]![0]!["schemaDelivery"] = "json_mode");

        MatrixValidation validation = ModelMatrix.Validate(book);

        Assert.Contains(validation.Errors, e => e.Path.EndsWith(".schemaDelivery", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stream_WithSchema_OneFinalFrame_CheckedValue()
    {
        _cells.Answer("m-chat@alpha", Text(Wrong)).Answer("m-chat@beta", Text(Valid));

        List<LlmChunk> frames = [];
        await foreach (LlmChunk frame in Port().StreamAsync(Ask()))
            frames.Add(frame);

        Assert.Equal(Valid, Assert.IsType<LlmChunk.Final>(Assert.Single(frames)).Answer.Text);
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

    private sealed class ReportsState(ICellStateStore inner) : ICellStateStore
    {
        public List<(string Cell, CellFailure? Failure)> Reports { get; } = [];

        public ValueTask<CellState> GetAsync(ModelCell cell, CancellationToken cancellationToken) => inner.GetAsync(cell, cancellationToken);

        public ValueTask ReportAsync(ModelCell cell, CellFailure? failure, CancellationToken cancellationToken)
        {
            Reports.Add((cell.Name, failure));
            return inner.ReportAsync(cell, failure, cancellationToken);
        }
    }
}
