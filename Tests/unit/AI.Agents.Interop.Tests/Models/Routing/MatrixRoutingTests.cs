using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Маршрутизатор матрицы: переход при каждом виде сбоя, выключение и проба, подмена модели, предел цены, условия,
/// стоимость. Цепочка decide: m-small (alpha, beta) → m-large (gamma).
/// </summary>
public sealed class MatrixRoutingTests
{
    private readonly ModelMatrix _matrix = ModelMatrix.Load(MatrixKit.Json);
    private readonly CellPorts _cells = new();
    private readonly ManualClock _clock = new();

    private IModelPort Port(RoutingOptions? options = null) =>
        ModelPort.Routed(_matrix, _cells.Recording, (options ?? new RoutingOptions()) with { Time = _clock });

    /// <summary>
    /// Окно ячейки вмещает вход и ответ; ответ без предела в запросе — предел ответа ячейки, а не ноль.
    /// m-small@alpha: окно 131072, ответ до 8192; m-small@beta: окно 65536, ответ до 4096.
    /// </summary>
    public static TheoryData<long, int?, string[]> WindowAdmission() => new()
    {
        { 1000, null, ["m-small@alpha", "m-small@beta"] },
        { 62000, null, ["m-small@alpha"] },
        { 62000, 1000, ["m-small@alpha", "m-small@beta"] },
        { 61440, null, ["m-small@alpha", "m-small@beta"] },
        { 61441, null, ["m-small@alpha"] },
    };

    [Theory]
    [MemberData(nameof(WindowAdmission))]
    public async Task Window_HoldsInputPlusAnswer_UnsetAnswerIsCellLimit(long input, int? maxTokens, string[] called)
    {
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.Network)).Answer("m-small@beta", MatrixKit.Failed(LlmFailure.Network));

        await Port(new RoutingOptions { InputEstimate = _ => input }).AskAsync(MatrixKit.Ask(new ModelRole("write"), maxTokens: maxTokens));

        Assert.Equal(called, _cells.Calls);
    }

    [Fact]
    public async Task Window_NoCellHoldsInputPlusCellAnswer_NoAdmissibleCell()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Port(new RoutingOptions { InputEstimate = _ => 125_000 }).AskAsync(MatrixKit.Ask(new ModelRole("write"))));
        Assert.Empty(_cells.Calls);
    }

    [Fact]
    public async Task WithoutPolicy_StaticOrder_FirstCellAnswers()
    {
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2"));

        LlmAnswer answer = await Port().AskAsync(MatrixKit.Ask());

        Assert.Equal(LlmStatus.Ok, answer.Status);
        Assert.Equal("vendor/m-small-v2", answer.Model);
        Assert.Equal("m-small@alpha", answer.Routing!.Cell);
        Assert.Empty(answer.Routing.Marks);
        Assert.Equal(["m-small@alpha"], _cells.Calls);
    }

    public static TheoryData<LlmFailure, CellFailure> FailureKinds() => new()
    {
        { LlmFailure.Network, CellFailure.Unavailable },
        { LlmFailure.ProviderRefusal, CellFailure.Unavailable },
        { LlmFailure.Access, CellFailure.KeyRefused },
        { LlmFailure.RateLimit, CellFailure.QuotaExhausted },
    };

    [Theory]
    [MemberData(nameof(FailureKinds))]
    public async Task CellFailure_NextCellAnswers_FailureCountedOnCell(LlmFailure failure, CellFailure expected)
    {
        var state = new RecordingState(new InMemoryCellStateStore(_clock));
        _cells.Answer("m-small@alpha", MatrixKit.Failed(failure)).Answer("m-small@beta", MatrixKit.Ok("m-small"));

        LlmAnswer answer = await Port(new RoutingOptions { State = state }).AskAsync(MatrixKit.Ask());

        Assert.Equal("m-small@beta", answer.Routing!.Cell);
        Assert.Equal(["m-small@alpha", "m-small@beta"], _cells.Calls);
        Assert.Equal([("m-small@alpha", (CellFailure?)expected), ("m-small@beta", null)], state.Reports);
    }

    [Fact]
    public async Task ModelCells_Exhausted_NextModelOfChain()
    {
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.Network))
            .Answer("m-small@beta", MatrixKit.Failed(LlmFailure.Network))
            .Answer("m-large@gamma", MatrixKit.Ok("vendor/m-large"));

        LlmAnswer answer = await Port().AskAsync(MatrixKit.Ask());

        Assert.Equal("m-large@gamma", answer.Routing!.Cell);
        Assert.Equal(["m-small@alpha", "m-small@beta", "m-large@gamma"], _cells.Calls);
    }

    [Fact]
    public async Task ContextOverflow_NoTransition_NotACellFailure()
    {
        var state = new RecordingState(new InMemoryCellStateStore(_clock));
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.ContextOverflow));

        LlmAnswer answer = await Port(new RoutingOptions { State = state }).AskAsync(MatrixKit.Ask());

        Assert.Equal(LlmFailure.ContextOverflow, answer.Failure);
        Assert.Equal(["m-small@alpha"], _cells.Calls);
        Assert.Empty(state.Reports);
    }

    [Fact]
    public async Task Cooldown_AfterNFailures_CellSkipped_ReturnsOnProbe()
    {
        // alpha: N = 2, T = 60 с.
        IModelPort port = Port();
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.Network)).Answer("m-small@beta", MatrixKit.Ok("m-small"));
        await port.AskAsync(MatrixKit.Ask());
        await port.AskAsync(MatrixKit.Ask());
        _cells.Calls.Clear();

        await port.AskAsync(MatrixKit.Ask());
        Assert.Equal(["m-small@beta"], _cells.Calls);

        // Срок вышел — проба. Сбой пробы — сразу снова выключена (без второго сбоя).
        _clock.Now += TimeSpan.FromSeconds(60);
        _cells.Calls.Clear();
        await port.AskAsync(MatrixKit.Ask());
        Assert.Equal(["m-small@alpha", "m-small@beta"], _cells.Calls);
        _cells.Calls.Clear();
        await port.AskAsync(MatrixKit.Ask());
        Assert.Equal(["m-small@beta"], _cells.Calls);

        // Удачная проба — ячейка снова первая.
        _clock.Now += TimeSpan.FromSeconds(60);
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2"));
        await port.AskAsync(MatrixKit.Ask());
        _cells.Calls.Clear();
        LlmAnswer answer = await port.AskAsync(MatrixKit.Ask());
        Assert.Equal("m-small@alpha", answer.Routing!.Cell);
        Assert.Equal(["m-small@alpha"], _cells.Calls);
    }

    [Fact]
    public async Task AllCellsCooling_NearestToReturnCalled_WithMark()
    {
        var state = new InMemoryCellStateStore(_clock);
        foreach (ModelCell cell in _matrix.Cells)
            for (int i = 0; i < cell.Cooldown.FailuresBeforeCooldown; i++)
                await state.ReportAsync(cell, CellFailure.Unavailable, default);
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2"));

        LlmAnswer answer = await Port(new RoutingOptions { State = state }).AskAsync(MatrixKit.Ask());

        Assert.Equal("m-small@alpha", answer.Routing!.Cell);
        Assert.Contains(RoutingMark.AllCellsCooling, answer.Routing.Marks);
    }

    [Fact]
    public async Task Substitution_OtherModelAnswered_CellFailure_NextCell()
    {
        var state = new RecordingState(new InMemoryCellStateStore(_clock));
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-tiny")).Answer("m-small@beta", MatrixKit.Ok("m-small"));

        LlmAnswer answer = await Port(new RoutingOptions { State = state }).AskAsync(MatrixKit.Ask());

        Assert.Equal("m-small@beta", answer.Routing!.Cell);
        Assert.Equal(CellFailure.ModelSubstituted, state.Reports[0].Failure);
    }

    [Fact]
    public async Task Substitution_NoModelField_MarkedUnchecked_NotAFailure()
    {
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2") with { Model = null });

        LlmAnswer answer = await Port().AskAsync(MatrixKit.Ask());

        Assert.Equal(LlmStatus.Ok, answer.Status);
        Assert.Equal("vendor/m-small-v2", answer.Model);
        Assert.Equal([RoutingMark.SubstitutionUnchecked], answer.Routing!.Marks);
    }

    [Fact]
    public async Task PriceLimit_ActualCostAbove_CellFailure_CostStillCounted()
    {
        // alpha: предел 0.05; 500К входа × 0.10 / 1М = 0.05, 1000 выхода × 0.40 / 1М = 0.0004 — выше предела.
        var state = new RecordingState(new InMemoryCellStateStore(_clock));
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2", input: 500_000, output: 1000))
            .Answer("m-small@beta", MatrixKit.Ok("m-small", input: 1000, output: 100));

        LlmAnswer answer = await Port(new RoutingOptions { State = state }).AskAsync(MatrixKit.Ask());

        Assert.Equal("m-small@beta", answer.Routing!.Cell);
        Assert.Equal(CellFailure.OverPriceLimit, state.Reports[0].Failure);
        Assert.Equal(0.0504m + (1000 * 0.12m + 100 * 0.45m) / 1_000_000m, answer.Usage!.Cost);
        Assert.Equal(501_000, answer.Usage.InputTokens);
    }

    [Fact]
    public async Task LastCellRefused_FailedWithReason_NotOk()
    {
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/x")).Answer("m-small@beta", MatrixKit.Ok("y"))
            .Answer("m-large@gamma", MatrixKit.Ok("z"));

        LlmAnswer answer = await Port().AskAsync(MatrixKit.Ask());

        Assert.Equal(LlmStatus.Failed, answer.Status);
        Assert.Contains("ответила модель z", answer.FailureDetail);
        Assert.DoesNotContain("ответила модель z", answer.FailureText);
        Assert.Equal("z", answer.Model);
    }

    [Fact]
    public async Task Tools_OnlyCellsThatSupportThem()
    {
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.Network)).Answer("m-large@gamma", MatrixKit.Ok("vendor/m-large"));

        LlmAnswer answer = await Port().AskAsync(MatrixKit.Ask(tools: true));

        Assert.Equal("m-large@gamma", answer.Routing!.Cell);
        Assert.Equal(["m-small@alpha", "m-large@gamma"], _cells.Calls);
    }

    [Fact]
    public async Task Admission_RoleTaskAndOutputLimit_Respected()
    {
        // judge: m-large для judge недопустима; ответ больше предела beta (4096) — только alpha.
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.Network));

        LlmAnswer answer = await Port().AskAsync(MatrixKit.Ask(ModelRole.Judge, maxTokens: 5000));

        Assert.Equal(["m-small@alpha"], _cells.Calls);
        Assert.Equal(LlmFailure.Network, answer.Failure);
    }

    [Fact]
    public async Task NoAdmissibleCell_Refused_NotGuessed()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Port().AskAsync(MatrixKit.Ask(ModelRole.Write, tools: true, maxTokens: 9000)));
    }

    [Fact]
    public async Task MixedCurrencies_CostNotSummed_Marked()
    {
        ModelMatrix matrix = ModelMatrix.Load(MatrixKit.With(root => MatrixKit.Cell(root, "m-small", 1)["price"]!["currency"] = "EUR"));
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.Network) with { Usage = new ModelUsage { InputTokens = 1000, OutputTokens = 0 } })
            .Answer("m-small@beta", MatrixKit.Ok("m-small"));

        LlmAnswer answer = await ModelPort.Routed(matrix, _cells.Recording).AskAsync(MatrixKit.Ask());

        Assert.Null(answer.Usage!.Cost);
        Assert.Contains(RoutingMark.MixedCurrency, answer.Routing!.Marks);
    }

    [Fact]
    public async Task Stream_FallbackOnlyBeforeFirstFrame_BrokenStreamCounted()
    {
        var state = new RecordingState(new InMemoryCellStateStore(_clock));
        _cells["m-small@alpha"].Frames.Add(new LlmChunk.Text { Chunk = "нача" });
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.Network)).Answer("m-small@beta", MatrixKit.Ok("m-small"));

        List<LlmChunk> frames = [];
        await foreach (LlmChunk frame in Port(new RoutingOptions { State = state }).StreamAsync(MatrixKit.Ask()))
            frames.Add(frame);

        LlmAnswer final = Assert.IsType<LlmChunk.Final>(frames[^1]).Answer;
        Assert.Equal("m-small@alpha", final.Routing!.Cell);
        Assert.Equal(LlmFailure.Network, final.Failure);
        Assert.Equal(["m-small@alpha"], _cells.Calls);
        Assert.Equal(CellFailure.StreamBroken, state.Reports[0].Failure);
    }

    [Fact]
    public async Task Stream_FailureBeforeFrames_NextCellStreams()
    {
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.RateLimit)).Answer("m-small@beta", MatrixKit.Ok("m-small"));
        _cells["m-small@beta"].Frames.Add(new LlmChunk.Text { Chunk = "ответ" });

        List<LlmChunk> frames = [];
        await foreach (LlmChunk frame in Port().StreamAsync(MatrixKit.Ask()))
            frames.Add(frame);

        Assert.Equal("ответ", Assert.IsType<LlmChunk.Text>(frames[0]).Chunk);
        Assert.Equal("m-small@beta", Assert.IsType<LlmChunk.Final>(frames[^1]).Answer.Routing!.Cell);
    }

    /// <summary>Хранилище состояния, которое запоминает отчеты.</summary>
    private sealed class RecordingState(ICellStateStore inner) : ICellStateStore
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
