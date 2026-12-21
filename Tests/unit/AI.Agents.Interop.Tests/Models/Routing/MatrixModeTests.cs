using System.Text.Json.Nodes;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;
using AI.LLM.Core.Models.Common.Requests;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Ось «режим» матрицы: выбор ячеек в каждом режиме, режим по умолчанию, незнакомый режим и пустая цепочка — код,
/// режим без выхода наружу не выбирает внешнюю ячейку даже по слову политики, ошибки валидатора, схема 1 и старые
/// адаптеры — один режим work с прежним порядком. Данные синтетические (<see cref="ModeKit"/>).
/// </summary>
public sealed class MatrixModeTests
{
    private static readonly ModelRole Answer = new("answer");
    private static readonly ModelRole Embed = new("embed");
    private readonly ModelMatrix _matrix = ModelMatrix.Load(ModeKit.Json);
    private readonly CellPorts _cells = new();

    private IModelPort Port(RoutingOptions? options = null) => ModelPort.Routed(_matrix, _cells.Recording, options);

    /// <summary>Все ячейки отвечают сбоем сети: порядок вызовов показывает весь выбор маршрутизатора.</summary>
    private void AllFail()
    {
        foreach (ModelCell cell in _matrix.Cells)
            _cells.Answer(cell.Name, MatrixKit.Failed(LlmFailure.Network));
    }

    private static ModelAsk Ask(ModelRole role, string? mode) => MatrixKit.Ask(role) with { Mode = mode };

    [Fact]
    public void Load_ModesProvidersAndEffectiveCellModes()
    {
        Assert.Equal(["personal", "work", "contour"], _matrix.Modes.Select(m => m.Name));
        Assert.False(_matrix.FindMode("contour")!.OutboundAllowed);
        Assert.Equal("work", _matrix.FindMode(null)!.Name);
        Assert.Null(_matrix.FindMode("vacation"));
        Assert.Equal(["personal"], _matrix.Cell("m-chat@alpha").Modes);
        Assert.True(_matrix.Cell("m-chat@alpha").Outbound);
        Assert.Equal(["contour"], _matrix.Cell("m-judge@local").Modes);
        Assert.False(_matrix.Cell("m-judge@local").Outbound);
        Assert.Empty(_matrix.ChainOf(Embed, "contour"));
    }

    public static TheoryData<string?, string[]> Selection() => new()
    {
        { "personal", ["m-chat@alpha", "m-chat@beta", "m-chat@local"] },
        { "work", ["m-chat@beta", "m-chat@local"] },
        { "contour", ["m-chat@local"] },
        { null, ["m-chat@beta", "m-chat@local"] },
    };

    [Theory]
    [MemberData(nameof(Selection))]
    public async Task EachMode_CallsOnlyItsCells_InFileOrder(string? mode, string[] expected)
    {
        AllFail();

        LlmAnswer answer = await Port().AskAsync(Ask(Answer, mode));

        Assert.Equal(expected, _cells.Calls);
        Assert.Equal(LlmFailure.Network, answer.Failure);
    }

    [Fact]
    public async Task CellNarrowsProviderModes_JudgeAtLocalOnlyInContour()
    {
        AllFail();

        await Port().AskAsync(Ask(new ModelRole("judge"), "work"));
        await Port().AskAsync(Ask(new ModelRole("judge"), "contour"));

        Assert.Equal(["m-judge@beta", "m-judge@local"], _cells.Calls);
    }

    [Fact]
    public async Task UnknownMode_RefusedByCode_NothingCalled()
    {
        LlmAnswer answer = await Port().AskAsync(Ask(Answer, "vacation"));
        LlmAnswer streamed = await FinalOf(Port().StreamAsync(Ask(Answer, "vacation")));

        Assert.Equal(LlmFailure.UnknownMode, answer.Failure);
        Assert.Equal(LlmStatus.Failed, answer.Status);
        Assert.Contains("vacation", answer.FailureDetail, StringComparison.Ordinal);
        Assert.Equal(LlmFailure.UnknownMode, streamed.Failure);
        Assert.Empty(_cells.Calls);
        Assert.False(ModelFallback.TryNext(answer));
    }

    [Fact]
    public async Task EmptyChain_RoleUnavailable_RefusedByCode_NothingCalled()
    {
        LlmAnswer answer = await Port().AskAsync(Ask(Embed, "contour"));
        LlmAnswer streamed = await FinalOf(Port().StreamAsync(Ask(Embed, "contour")));

        Assert.Equal(LlmFailure.RoleUnavailable, answer.Failure);
        Assert.Equal(LlmFailure.RoleUnavailable, streamed.Failure);
        Assert.Empty(_cells.Calls);
    }

    [Fact]
    public async Task Contour_PolicyPutsOutboundCellFirst_Refused_OutboundNeverCalled()
    {
        var measurements = new InMemoryCellMeasurements(window: 50, minCalls: 1);
        await measurements.RecordAsync(new CellMeasurement
        {
            Cell = _matrix.Cell("m-chat@local"), At = DateTimeOffset.UnixEpoch, ContextTokens = 100, UncachedInputTokens = 100, CachedInputTokens = 0, OutputTokens = 10,
        }, default);
        OrderRequest? seen = null;
        var policy = new DelegatePolicy((request, _) =>
        {
            seen = request;
            return ValueTask.FromResult<IReadOnlyList<ModelCell>>([_matrix.Cell("m-chat@alpha"), .. request.Cells.Select(c => c.Cell)]);
        });
        _cells.Answer("m-chat@local", MatrixKit.Ok("m-chat-q4"));

        LlmAnswer answer = await Port(new RoutingOptions { Policy = policy, Measurements = measurements }).AskAsync(Ask(Answer, "contour"));

        Assert.Equal(1, policy.Calls);
        Assert.Equal("contour", seen!.Mode);
        Assert.All(seen.Cells, c => Assert.False(c.Cell.Outbound));
        Assert.Contains(RoutingMark.PolicyRefused, answer.Routing!.Marks);
        Assert.Equal(["m-chat@local"], _cells.Calls);
        Assert.Equal(LlmStatus.Ok, answer.Status);
    }

    public static TheoryData<string, MatrixIssueKind, string> ValidatorErrors() => new()
    {
        // Провайдер с выходом наружу в режиме без выхода: ячейка beta могла бы попасть в цепочку contour.
        { ModeKit.With(a => a["providers"]!["beta"]!["modes"]!.AsArray().Add("contour")), MatrixIssueKind.OutboundInClosedMode, "$.aif.providers.beta.modes" },
        { ModeKit.With(a => a["providers"]!["alpha"]!["modes"]!.AsArray().Add("holiday")), MatrixIssueKind.UnknownMode, "$.aif.providers.alpha.modes" },
        { ModeKit.With(a => a["providers"]!["alpha"]!.AsObject().Remove("outbound")), MatrixIssueKind.Missing, "$.aif.providers.alpha.outbound" },
        { ModeKit.With(a => a["modes"]!["work"]!.AsObject().Remove("outboundAllowed")), MatrixIssueKind.Missing, "$.aif.modes.work.outboundAllowed" },
        // Ячейка может сузить режимы провайдера, но не расширить.
        { ModeKit.With(a => a["models"]!["m-chat"]!["cells"]![0]!["modes"] = new JsonArray("work")), MatrixIssueKind.Contradiction, "$.aif.models.m-chat.cells[0].modes" },
        { ModeKit.With(a => a["models"]!["m-chat"]!["cells"]![0]!["provider"] = "gamma"), MatrixIssueKind.UnknownProvider, "$.aif.models.m-chat.cells[0].provider" },
        { ModeKit.With(a => a["chains"]!["answer"]!.AsObject().Remove("contour")), MatrixIssueKind.UndeclaredPair, "$.aif.chains.answer.contour" },
        { ModeKit.With(a => a["chains"]!["answer"]!["holiday"] = new JsonArray("m-chat")), MatrixIssueKind.UnknownMode, "$.aif.chains.answer.holiday" },
        { ModeKit.With(a => a["chains"]!["answer"]!["contour"] = null), MatrixIssueKind.Missing, "$.aif.chains.answer.contour" },
        // В цепочке contour модель, у которой есть только внешние ячейки.
        { ModeKit.With(a => a["chains"]!["embed"]!["contour"] = new JsonArray("m-embed")), MatrixIssueKind.NoAdmissibleCells, "$.aif.chains.embed.contour[0]" },
        { ModeKit.With(a => a["chains"]!["answer"] = new JsonArray("m-chat")), MatrixIssueKind.Missing, "$.aif.chains.answer" },
        { ModeKit.With(a => a.AsObject().Remove("providers")), MatrixIssueKind.Missing, "$.aif.providers" },
    };

    [Theory]
    [MemberData(nameof(ValidatorErrors))]
    public void Validator_BrokenModeData_LoadError(string json, MatrixIssueKind kind, string path)
    {
        MatrixValidation validation = ModelMatrix.Validate(json);

        Assert.Contains(validation.Errors, e => e.Kind == kind && e.Path == path);
        Assert.Throws<InvalidDataException>(() => ModelMatrix.Load(json));
    }

    [Fact]
    public async Task SchemaV1_ReadAsSingleWorkMode()
    {
        ModelMatrix old = ModelMatrix.Load(MatrixKit.Json);
        var cells = new CellPorts();
        cells.Answer("m-small@alpha", MatrixKit.Ok("vendor/m-small-v2"));

        LlmAnswer work = await ModelPort.Routed(old, cells.Recording).AskAsync(MatrixKit.Ask() with { Mode = "work" });
        LlmAnswer personal = await ModelPort.Routed(old, cells.Recording).AskAsync(MatrixKit.Ask() with { Mode = "personal" });

        Assert.Equal(1, old.SchemaVersion);
        Assert.Equal(["work"], old.Modes.Select(m => m.Name));
        Assert.Equal(old.ChainOf(ModelRole.Decide), old.ChainOf(ModelRole.Decide, "work"));
        Assert.All(old.Cells, c => Assert.Equal(["work"], c.Modes));
        Assert.Equal(LlmStatus.Ok, work.Status);
        Assert.Equal(LlmFailure.UnknownMode, personal.Failure);
        Assert.Equal(["m-small@alpha"], cells.Calls);
    }

#pragma warning disable CS0618 // проверяются старые адаптеры
    [Fact]
    public async Task OldChains_OneWorkMode_SameCallOrder()
    {
        var first = new FakePort { Answer = MatrixKit.Failed(LlmFailure.Network) };
        var second = new FakePort { Answer = MatrixKit.Failed(LlmFailure.RateLimit) };
        var third = new FakePort { Answer = MatrixKit.Ok("m-3") };
        IModelPort port = ModelPort.Routed(new Dictionary<ModelRole, IReadOnlyList<ModelSlot>>
        {
            [ModelRole.Decide] = [new ModelSlot("m-1", first), new ModelSlot("m-2", second), new ModelSlot("m-3", third)],
        });

        LlmAnswer answer = await port.AskAsync(MatrixKit.Ask());
        LlmAnswer personal = await port.AskAsync(MatrixKit.Ask() with { Mode = "personal" });

        Assert.Equal("m-3", answer.Model);
        Assert.Equal([1, 1, 1], new[] { first.Asks.Count, second.Asks.Count, third.Asks.Count });
        Assert.Equal(LlmFailure.UnknownMode, personal.Failure);
    }

    [Fact]
    public async Task OldChains_LongInputWithoutAnswerLimit_StillAdmitted()
    {
        var port = new FakePort { Answer = MatrixKit.Ok("m-1") };
        IModelPort routed = ModelPort.Routed(new Dictionary<ModelRole, IReadOnlyList<ModelSlot>> { [ModelRole.Decide] = [new ModelSlot("m-1", port)] });

        LlmAnswer answer = await routed.AskAsync(MatrixKit.Ask(text: new string('я', 4_000_000)));

        Assert.Equal(LlmStatus.Ok, answer.Status);
    }

    [Fact]
    public async Task OldProviderPreference_OneWorkMode_ProvidersInListOrder()
    {
        var calls = new List<string>();
        IModelPort port = ModelPort.Routed(ModelRole.Decide, "vendor/m", ProviderPreference.Create(["p1", "p2", "p3", "p4"]),
            provider => new NamedPort(provider, calls, provider == "p3"));

        LlmAnswer answer = await port.AskAsync(MatrixKit.Ask());

        Assert.Equal(["p1", "p2", "p3"], calls);
        Assert.Equal(LlmStatus.Ok, answer.Status);
        Assert.Equal("vendor/m@p3", answer.Routing!.Cell);
    }

    [Fact]
    public async Task OldProviderPreference_IgnoredProviderSkipped_UnsupportedFiltersRefused()
    {
        var calls = new List<string>();
        var preference = ProviderPreference.Create(["p1", "p2"]);
        preference.Ignore = ["p1"];

        await ModelPort.Routed(ModelRole.Decide, "vendor/m", preference, p => new NamedPort(p, calls, true)).AskAsync(MatrixKit.Ask());

        Assert.Equal(["p2"], calls);
        var sorted = ProviderPreference.Create(["p1"]);
        sorted.Sort = "price";
        Assert.Throws<NotSupportedException>(() => ModelPort.Routed(ModelRole.Decide, "vendor/m", sorted, p => new NamedPort(p, calls, true)));
        Assert.Throws<ArgumentException>(() => ModelPort.Routed(ModelRole.Decide, "vendor/m", ProviderPreference.Create(["p1", "p1"]), p => new NamedPort(p, calls, true)));
    }
#pragma warning restore CS0618

    [Fact]
    public void Describe_RoleOnlyOutsideWork_TakesFirstNonEmptyMode()
    {
        string json = ModeKit.With(a => a["chains"]!["embed"]!["work"] = new JsonArray());
        IModelPort port = ModelPort.Routed(ModelMatrix.Load(json), _cells.Recording);

        Assert.NotNull(port.Describe(Embed));
        Assert.NotNull(port.Describe(Answer));
    }

    [Fact]
    public void Editor_Table_ShowsModesProvidersAndUnavailablePairs()
    {
        string table = MatrixEditor.Table(_matrix);

        Assert.Contains("режим contour: без выхода наружу", table, StringComparison.Ordinal);
        Assert.Contains("провайдер alpha (наружу): personal", table, StringComparison.Ordinal);
        Assert.Contains("цепочка embed [contour]: роль недоступна", table, StringComparison.Ordinal);
        Assert.Contains("цепочка answer [work]: m-chat", table, StringComparison.Ordinal);
    }

    private static async Task<LlmAnswer> FinalOf(IAsyncEnumerable<LlmChunk> stream)
    {
        LlmAnswer? last = null;
        await foreach (LlmChunk chunk in stream)
            if (chunk is LlmChunk.Final final)
                last = final.Answer;
        return last ?? throw new InvalidOperationException("Поток без итога.");
    }

    /// <summary>Порт провайдера, который пишет свое имя в журнал вызовов.</summary>
    private sealed class NamedPort(string name, List<string> calls, bool ok) : IModelPort
    {
        public Task<LlmAnswer> AskAsync(ModelAsk ask, CancellationToken cancellationToken = default)
        {
            calls.Add(name);
            return Task.FromResult(ok ? MatrixKit.Ok("vendor/m") : MatrixKit.Failed(LlmFailure.Network));
        }

        public IAsyncEnumerable<LlmChunk> StreamAsync(ModelAsk ask, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ModelCapabilities Describe(ModelRole role) => ModelKit.Capabilities();
    }
}
