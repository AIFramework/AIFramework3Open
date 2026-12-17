using System.Text.Json.Nodes;
using AI.Agents.Contracts.Engines;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Tools;
using AI.Agents.Interop.Engines;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.ReAct;
using AI.Agents.Interop.Tests.Effects;
using Xunit;

namespace AI.Agents.Interop.Tests.Engines;

/// <summary>
/// E29 (волна 8), класс случаев: приемка шага в движке plan — параметр и по умолчанию выключена. Прежде без
/// параметра работали маркеры отказа и отвергали готовые ответы, где слово-маркер — часть результата
/// («Исправлен timeout…», «Ошибка: нет»), а шаг уходил на повтор. Маркеры остались явным режимом.
/// </summary>
public sealed class EngineAcceptanceTests
{
    private static readonly ModelCapabilities Caps = new()
    {
        ToolCalling = true, Images = false, Audio = false, StructuredOutput = true, Streaming = false,
    };

    private const string Plan = """{"steps":[{"id":"s1","description":"Починить клиент","done_when":"клиент работает","depends_on":[]}]}""";

    private static EngineInput Input(ScriptedClient client, JsonObject? options) => new()
    {
        RunId = "run-acceptance",
        Task = new EngineTask { Text = "Почини клиент" },
        Tools = new FreshSource("lookup").AsToolSet([Kit.Spec("lookup", ToolAction.Read) with { Idempotency = ToolIdempotency.Idempotent }]),
        Model = ModelPort.Fixed(client, Caps),
        Budget = new TestBudget(),
        Options = options,
    };

    /// <summary>Готовые ответы, в которых есть слово из маркеров отказа.</summary>
    public static TheoryData<string> AnswersWithMarkerWords() => new()
    {
        "Исправлен timeout в клиенте: срок поднят до 120 с",
        "Ответ: 42. Ошибка: нет.",
        "Exception handling added; all tests pass",
        "Готово, blocked-список очищен",
    };

    [Theory]
    [MemberData(nameof(AnswersWithMarkerWords))]
    public async Task NoAcceptanceOption_StepAnswerGoesOn_NoRetry(string answer)
    {
        ScriptedClient client = new ScriptedClient().Then(ScriptedClient.Text(Plan)).Then(ScriptedClient.Text(answer));

        List<EngineEvent> events = await Kit.ReadAll(new PlanningEngineAdapter().RunAsync(Input(client, options: null)));

        Assert.Equal(EngineStatus.Done, Assert.IsType<EngineEvent.Finished>(events[^1]).Result.Status);
        Assert.Equal(2, client.Settings.Count);
    }

    [Theory]
    [MemberData(nameof(AnswersWithMarkerWords))]
    public async Task MarkersOption_IsExplicitOldMode_StepRetried(string answer)
    {
        ScriptedClient client = new ScriptedClient().Then(ScriptedClient.Text(Plan)).Then(ScriptedClient.Text(answer));

        await Kit.ReadAll(new PlanningEngineAdapter().RunAsync(Input(client, new JsonObject { ["acceptance"] = "markers" })));

        Assert.True(client.Settings.Count > 2, "маркер в ответе — отказ, шаг повторен");
    }

    [Fact]
    public async Task UnknownAcceptance_RefusedByCode()
    {
        List<EngineEvent> events = await Kit.ReadAll(new PlanningEngineAdapter().RunAsync(
            Input(new ScriptedClient(), new JsonObject { ["acceptance"] = "strict" })));

        Assert.NotEqual(EngineStatus.Done, Assert.IsType<EngineEvent.Finished>(events[^1]).Result.Status);
    }
}
