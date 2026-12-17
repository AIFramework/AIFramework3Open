using System.Text.Json.Nodes;
using AI.Agents.Contracts.Engines;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Tools;
using AI.Agents.Interop.Engines;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.ReAct;
using AI.Agents.Interop.Tests.Effects;
using AI.LLM.Core.Models.Common.Requests;
using Xunit;

namespace AI.Agents.Interop.Tests.Engines;

/// <summary>
/// E1 (волна 8), класс случаев: ни один вызов модели движком (шаг ReAct нативно и текстом, план, приемка шага) не
/// задает от себя ни температуру, ни предел ответа, ни выборку. Прежде старые части подставляли 1200, 800, 4096 и
/// 16 токенов и температуры 0.1, 0, 0.2, 0, хотя вызывающий через порт ничего не задавал.
/// </summary>
public sealed class EngineSettingsTests
{
    private static readonly ModelCapabilities Caps = new()
    {
        ToolCalling = true, Images = false, Audio = false, StructuredOutput = true, Streaming = false,
    };

    private static EngineInput Input(ScriptedClient client, JsonObject? options) => new()
    {
        RunId = "run-settings",
        Task = new EngineTask { Text = "Какой курс евро?" },
        Tools = new FreshSource("lookup").AsToolSet([Kit.Spec("lookup", ToolAction.Read) with { Idempotency = ToolIdempotency.Idempotent }]),
        Model = ModelPort.Fixed(client, Caps),
        Budget = new TestBudget(),
        Options = options,
    };

    private static void AssertNothingSet(ScriptedClient client)
    {
        Assert.NotEmpty(client.Settings);
        foreach (GenerateSettings settings in client.Settings)
        {
            Assert.Equal<object?>(
                [null, null, null, null, null, null],
                [settings.Temperature, settings.TopP, settings.TopK, settings.MinTokens, settings.MaxTokens, settings.RepetitionPenalty]);
        }
    }

    [Theory]
    [InlineData("native")]
    [InlineData("json")]
    public async Task React_SetsNoSamplingOrLength(string decisions)
    {
        var client = new ScriptedClient();

        await Kit.ReadAll(new ReActEngineAdapter().RunAsync(
            Input(client, new JsonObject { ["decisions"] = decisions, ["maxIterations"] = 2 })));

        AssertNothingSet(client);
    }

    [Fact]
    public async Task Plan_WithModelAcceptance_SetsNoSamplingOrLength()
    {
        ScriptedClient client = new ScriptedClient()
            .Then(ScriptedClient.Text("""{"steps":[{"id":"s1","description":"Узнать курс евро","done_when":"назван курс","depends_on":[]}]}"""))
            .Then(ScriptedClient.Text("Курс евро: 101,5"))
            .Then(ScriptedClient.Text("""{"verdict":"yes","reason":"курс назван"}"""));

        List<EngineEvent> events = await Kit.ReadAll(new PlanningEngineAdapter().RunAsync(
            Input(client, new JsonObject { ["acceptance"] = "model" })));

        Assert.Equal(EngineStatus.Done, Assert.IsType<EngineEvent.Finished>(events[^1]).Result.Status);
        Assert.Equal(3, client.Settings.Count);
        AssertNothingSet(client);
    }
}
