using System.Text.Json.Nodes;
using AI.Agents.Contracts.Engines;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Contracts.Tools;
using AI.Agents.Interop.Engines;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;
using AI.Agents.Interop.ReAct;
using AI.Agents.Interop.Tests.Effects;
using AI.LLM.Clients.Base;
using AI.LLM.Core.Abstractions;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Infrastructure.Resilience;
using Xunit;

namespace AI.Agents.Interop.Tests.Models.Routing;

/// <summary>
/// Код отказа матрицы доходит до вызывающего на любом входе без подмены (записка MAS, работа 4): книга, где цепочка
/// decide в режиме work пуста (<see cref="LlmFailure.RoleUnavailable"/>), и режим vacation, которого нет
/// (<see cref="LlmFailure.UnknownMode"/>). На каждом входе — тот же код, ноль вызовов модели, ноль повторов.
/// </summary>
public sealed class RefusalCodeTests
{
    private static readonly string Book = ModeKit.With(aif => aif["chains"]!["decide"] = new JsonObject
    {
        ["personal"] = new JsonArray("m-chat"), ["work"] = new JsonArray(), ["contour"] = new JsonArray("m-chat"),
    });

    private readonly CellPorts _cells = new();

    private IModelPort Port() => ModelPort.Routed(ModelMatrix.Load(Book), _cells.Recording);

    private static ModelAsk Ask(string? mode) => new()
    {
        Role = ModelRole.Decide,
        Mode = mode,
        Messages = [ModelKit.Text(MessageRole.User, "вопрос")],
        ToolMode = ToolMode.None,
    };

    public static TheoryData<string?, LlmFailure> Refusals() => new()
    {
        { "work", LlmFailure.RoleUnavailable },
        { null, LlmFailure.RoleUnavailable },
        { "vacation", LlmFailure.UnknownMode },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Port_Stream_Watched_SameCode_NoModelCall(string? mode, LlmFailure expected)
    {
        IModelPort port = Port();
        IModelPort watched = port.Watched(new StreamWatch { FirstChunk = TimeSpan.FromSeconds(5), Idle = TimeSpan.FromSeconds(5) });

        LlmAnswer asked = await port.AskAsync(Ask(mode));
        LlmChunk streamed = Assert.Single(await Collect(port.StreamAsync(Ask(mode))));
        LlmAnswer viaWatch = await watched.AskAsync(Ask(mode));

        Assert.Equal(expected, asked.Failure);
        Assert.Equal(expected, Assert.IsType<LlmChunk.Final>(streamed).Answer.Failure);
        Assert.Equal(expected, viaWatch.Failure);
        Assert.Empty(_cells.Calls);
    }

    /// <summary>Клиент старой формы над портом: все четыре Send* бросают исключение с тем же кодом, без повтора.</summary>
    [Fact]
    public async Task AsLlmClient_EverySend_SameCode_NotRetryable()
    {
        ILLMClient client = Port().AsLlmClient(ModelRole.Decide, new CapturingLog().Logger);
        List<LLMMessage> messages = [new("user", "вопрос")];
        Func<Task>[] sends =
        [
            () => client.SendAsync("вопрос"),
            () => client.SendAsync(messages),
            () => client.SendFullAsync(messages),
            () => client.SendFullAsync(messages, null!, _ => { }),
        ];

        foreach (Func<Task> send in sends)
        {
            LlmRequestException error = await Assert.ThrowsAsync<LlmRequestException>(send);
            Assert.Equal(LlmFailure.RoleUnavailable, ModelTranslation.FailureOf(error));
            Assert.False(error.IsRetryable);
            Assert.Null(error.StatusCode);
            Assert.Equal(FailureKind.Fatal, RetryPolicy.Classify(error, RepeatSafety.Safe));
        }

        int attempts = 0;
        await Assert.ThrowsAsync<LlmRequestException>(() => RetryPolicy.Default.RunAsync(
            (_, ct) => { attempts++; return client.SendFullAsync(messages, null!, ct); }, RepeatSafety.Safe));
        Assert.Equal(1, attempts);
        Assert.Empty(_cells.Calls);
    }

    /// <summary>Порт над клиентом над портом: код тот же, и к следующей модели запасная цепочка не переходит.</summary>
    [Fact]
    public async Task PortOverAsLlmClient_SameCode_NoFallback()
    {
        IModelPort outer = Port().AsLlmClient(ModelRole.Decide, new CapturingLog().Logger).AsModelPort(ModelKit.Capabilities(), log: new CapturingLog().Logger);

        LlmAnswer answer = await outer.AskAsync(Ask(mode: null));

        Assert.Equal(LlmFailure.RoleUnavailable, answer.Failure);
        Assert.False(ModelFallback.TryNext(answer));
        Assert.Empty(_cells.Calls);
    }

    [Theory]
    [InlineData("react")]
    [InlineData("plan")]
    public async Task Engines_ReportTheCode_NotOther(string engine)
    {
        var input = new EngineInput
        {
            RunId = "run-refusal",
            Task = new EngineTask { Text = "Какой курс евро?" },
            Tools = new FreshSource("lookup").AsToolSet([Kit.Spec("lookup", ToolAction.Read) with { Idempotency = ToolIdempotency.Idempotent }]),
            Model = Port(),
            Budget = new TestBudget(),
        };
        IEngine adapter = engine == "react" ? new ReActEngineAdapter() : new PlanningEngineAdapter();

        List<EngineEvent> events = await Kit.ReadAll(adapter.RunAsync(input));

        EngineResult result = Assert.IsType<EngineEvent.Finished>(events[^1]).Result;
        Assert.Equal((EngineStatus.Failed, StopCode.ModelFailure), (result.Status, result.StopCode));
        Assert.StartsWith(LlmFailure.RoleUnavailable + ":", Assert.Single(result.Unfinished!), StringComparison.Ordinal);
        Assert.Empty(_cells.Calls);
    }

    private static async Task<List<LlmChunk>> Collect(IAsyncEnumerable<LlmChunk> frames)
    {
        List<LlmChunk> list = [];
        await foreach (LlmChunk frame in frames)
            list.Add(frame);
        return list;
    }
}
