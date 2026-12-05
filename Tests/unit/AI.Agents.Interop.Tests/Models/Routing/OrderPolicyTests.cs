using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Политика порядка: порядок по замерам, каждый вид отказа (статический порядок и отметка), условия не обходятся,
/// отмена вызова — не отказ, корзины замеров.
/// </summary>
public sealed class OrderPolicyTests
{
    private readonly ModelMatrix _matrix = ModelMatrix.Load(MatrixKit.Json);
    private readonly CellPorts _cells = new();
    private readonly ListJournal _journal = new();
    private readonly InMemoryCellMeasurements _measurements = new(window: 50, minCalls: 5);

    private ModelCell Alpha => _matrix.Cell("m-small@alpha");

    private ModelCell Beta => _matrix.Cell("m-small@beta");

    private IModelPort Port(IModelOrderPolicy policy, TimeSpan? timeout = null) => ModelPort.Routed(_matrix, _cells.Recording, new RoutingOptions
    {
        Policy = policy,
        PolicyTimeout = timeout ?? TimeSpan.FromSeconds(5),
        Measurements = _measurements,
        Journal = _journal,
    });

    private async Task Measure(ModelCell cell, int calls, long output = 100, CellFailure? failure = null)
    {
        for (int i = 0; i < calls; i++)
            await _measurements.RecordAsync(Measurement(cell, 100, output, failure), default);
    }

    private static CellMeasurement Measurement(ModelCell cell, long context, long output = 0, CellFailure? failure = null) => new()
    {
        Cell = cell, At = DateTimeOffset.UnixEpoch, ContextTokens = context, UncachedInputTokens = 1000, CachedInputTokens = 0, OutputTokens = output, Failure = failure,
    };

    private static DelegatePolicy Reversed() => new((request, _) => ValueTask.FromResult<IReadOnlyList<ModelCell>>([.. request.Cells.Select(c => c.Cell).Reverse()]));

    [Fact]
    public async Task NoStats_StaticOrder_PolicyNotAsked_Marked()
    {
        DelegatePolicy policy = Reversed();
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2"));

        LlmAnswer answer = await Port(policy).AskAsync(MatrixKit.Ask());

        Assert.Equal(0, policy.Calls);
        Assert.Equal("m-small@alpha", answer.Routing!.Cell);
        Assert.Contains(RoutingMark.StaticOrderNoStats, answer.Routing.Marks);
        Assert.False(Assert.Single(_journal.Decisions).PolicyAsked);
    }

    [Fact]
    public async Task WithStats_OrderByMeasurements_CheapestFirst()
    {
        await Measure(Alpha, 5, output: 10_000);
        await Measure(Beta, 5, output: 10);
        var policy = new DelegatePolicy((request, _) =>
            ValueTask.FromResult<IReadOnlyList<ModelCell>>([.. request.Cells.OrderBy(c => c.Stats?.MeanCost).Select(c => c.Cell)]));
        _cells.Answer("m-small@beta", MatrixKit.Ok("m-small"));

        LlmAnswer answer = await Port(policy).AskAsync(MatrixKit.Ask());

        Assert.Equal("m-small@beta", answer.Routing!.Cell);
        Assert.Empty(answer.Routing.Marks);
        RoutingDecision decision = Assert.Single(_journal.Decisions);
        Assert.Equal(["m-small@alpha", "m-small@beta"], decision.Offered);
        Assert.Equal(["m-small@beta", "m-small@alpha"], decision.Ordered);
        Assert.Null(decision.Refusal);
    }

    public static TheoryData<PolicyRefusal> Refusals() => [PolicyRefusal.Subset, PolicyRefusal.ForeignCell, PolicyRefusal.Empty, PolicyRefusal.Exception, PolicyRefusal.Timeout];

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task BadAnswer_StaticOrder_Marked_Journaled(PolicyRefusal refusal)
    {
        await Measure(Alpha, 5);
        ModelCell foreign = ModelMatrix.Load(MatrixKit.Json).Cell("m-small@beta");
        var policy = new DelegatePolicy(async (request, token) =>
        {
            switch (refusal)
            {
                case PolicyRefusal.Subset: return [request.Cells[1].Cell];
                case PolicyRefusal.ForeignCell: return [foreign, request.Cells[0].Cell];
                case PolicyRefusal.Empty: return [];
                case PolicyRefusal.Exception: throw new InvalidOperationException("политика сломалась");
                default:
                    await Task.Delay(Timeout.Infinite, CancellationToken.None);
                    return [];
            }
        });
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2"));

        LlmAnswer answer = await Port(policy, TimeSpan.FromMilliseconds(100)).AskAsync(MatrixKit.Ask());

        Assert.Equal("m-small@alpha", answer.Routing!.Cell);
        Assert.Contains(RoutingMark.PolicyRefused, answer.Routing.Marks);
        Assert.Equal(refusal, Assert.Single(_journal.Decisions).Refusal);
    }

    [Fact]
    public async Task Policy_CannotBypassAdmission_InadmissibleCellNeverCalled()
    {
        // Вызов с инструментами: beta недопустима. Политика пытается подсунуть ее — это чужая ячейка, отказ.
        await Measure(Alpha, 5);
        var policy = new DelegatePolicy((request, _) => ValueTask.FromResult<IReadOnlyList<ModelCell>>([Beta, .. request.Cells.Select(c => c.Cell)]));
        _cells.Answer("m-small@alpha", MatrixKit.Failed(LlmFailure.Network)).Answer("m-large@gamma", MatrixKit.Ok("vendor/m-large"));

        LlmAnswer answer = await Port(policy).AskAsync(MatrixKit.Ask(tools: true));

        Assert.DoesNotContain("m-small@beta", _cells.Calls);
        Assert.Equal(PolicyRefusal.ForeignCell, _journal.Decisions[0].Refusal);
        Assert.Equal("m-large@gamma", answer.Routing!.Cell);
    }

    [Fact]
    public async Task Policy_SeesOnlyAdmissibleCellsWithRequestFigures()
    {
        await Measure(Alpha, 5);
        OrderRequest? seen = null;
        var policy = new DelegatePolicy((request, _) =>
        {
            seen = request;
            return ValueTask.FromResult<IReadOnlyList<ModelCell>>([.. request.Cells.Select(c => c.Cell)]);
        });
        _cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2"));

        await Port(policy).AskAsync(MatrixKit.Ask(tools: true, maxTokens: 500, text: new string('а', 400)) with { TaskKind = "extract" });

        Assert.NotNull(seen);
        Assert.Equal([Alpha], seen.Cells.Select(c => c.Cell));
        Assert.Equal(100, seen.InputTokens);
        Assert.Equal(500L, seen.ExpectedOutputTokens);
        Assert.Equal("extract", seen.TaskKind);
        Assert.NotNull(seen.Cells[0].Stats);
    }

    [Fact]
    public async Task CallerCancels_WholeCallCancelled_NotAPolicyRefusal()
    {
        await Measure(Alpha, 5);
        using var cancel = new CancellationTokenSource();
        var policy = new DelegatePolicy(async (_, token) =>
        {
            cancel.Cancel();
            await Task.Delay(Timeout.Infinite, token);
            return [];
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Port(policy).AskAsync(MatrixKit.Ask(), cancel.Token));
        Assert.Empty(_cells.Calls);
        Assert.Empty(_journal.Decisions);
    }

    [Theory]
    [InlineData(1, 12)]
    [InlineData(4096, 12)]
    [InlineData(4097, 13)]
    [InlineData(8192, 13)]
    [InlineData(1_048_576, 20)]
    [InlineData(10_000_000, 20)]
    public void Buckets_PowersOfTwo_From4KTo1M(long tokens, int bucket)
    {
        Assert.Equal(bucket, InMemoryCellMeasurements.BucketOf(tokens));
    }

    [Fact]
    public async Task Buckets_StatsOnlyWithinOneBucket_WindowSlides()
    {
        var measurements = new InMemoryCellMeasurements(window: 6, minCalls: 5);
        for (int i = 0; i < 5; i++)
            await measurements.RecordAsync(Measurement(Alpha, 3000), default);
        for (int i = 0; i < 4; i++)
            await measurements.RecordAsync(Measurement(Alpha, 6000, failure: CellFailure.Unavailable), default);

        Assert.Equal(0.0, (await measurements.StatsAsync(Alpha, 100, default))!.FailureRate);
        Assert.Null(await measurements.StatsAsync(Alpha, 6000, default));

        // Окно 6: два новых сбоя вытесняют две удачи.
        for (int i = 0; i < 2; i++)
            await measurements.RecordAsync(Measurement(Alpha, 3000, failure: CellFailure.Unavailable), default);
        CellStats stats = (await measurements.StatsAsync(Alpha, 3000, default))!;
        Assert.Equal(6, stats.Calls);
        Assert.Equal(2.0 / 6, stats.FailureRate, 10);
        Assert.Equal(1000 * 0.10m / 1_000_000m, stats.MeanCost);
    }

    [Fact]
    public async Task ObsoleteChains_SameOrderAsBefore_ViaMatrix()
    {
        var calls = new CellPorts();
        calls.Answer("primary", MatrixKit.Failed(LlmFailure.RateLimit)).Answer("backup", MatrixKit.Ok("other-name"));
#pragma warning disable CS0618 // проверяется адаптер старых цепочек
        IModelPort port = ModelPort.Routed(new Dictionary<ModelRole, IReadOnlyList<ModelSlot>>
        {
            [ModelRole.Decide] = [new("model-primary", calls["primary"]), new("model-backup", calls["backup"])],
        });
#pragma warning restore CS0618

        LlmAnswer answer = await port.AskAsync(MatrixKit.Ask());

        // Имя модели у провайдера в старых цепочках не сверяется: ответ «other-name» — не подмена.
        Assert.Equal(LlmStatus.Ok, answer.Status);
        Assert.Equal("other-name", answer.Model);
        Assert.Single(calls["primary"].Asks);
        Assert.Single(calls["backup"].Asks);
    }
}
