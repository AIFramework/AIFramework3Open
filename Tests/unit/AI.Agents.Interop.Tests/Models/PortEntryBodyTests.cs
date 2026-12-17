using System.Net;
using System.Text;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models;
using AI.Agents.Interop.Models.Routing;
using AI.Agents.Interop.Tests.Models.Routing;
using AI.LLM.API.LLMAPI;
using AI.LLM.Clients.Base;
using AI.LLM.Core.Abstractions;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Infrastructure.Http;
using AI.LLM.Infrastructure.Resilience;
using AI.LLM.Services.LLM;
using Xunit;

namespace AI.Agents.Interop.Tests.Models;

/// <summary>
/// AsLlmClient (а), Ш2: каждый вход в модель без настроек дает одно и то же тело запроса — путь контракта, мост
/// <c>AsLlmClient</c>, начальные настройки порта и старые адаптеры (<c>LLMBase</c>, <c>ChatLLMApi</c>, тело
/// <c>SendDataLLM</c>). Незаданное не уходит; предел ответа над матрицей — предел ячейки. Тело снимается с провода.
/// </summary>
#pragma warning disable CS0618 // старые адаптеры проверяются намеренно
public sealed class PortEntryBodyTests
{
    private const string NothingSet = """{"model":"модель","messages":[{"role":"user","content":"вопрос"}],"stream":true}""";

    private static readonly ModelRole Role = ModelRole.Decide;

    /// <summary>Провод с записью тела.</summary>
    public sealed class Wire : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            const string sse = "data: {\"choices\":[{\"delta\":{\"content\":\"ok\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sse, Encoding.UTF8, "text/event-stream") };
        }

        public ChatLLMApi Api() =>
            new(new ProviderHttpClient(new ProviderHttpClientOptions { Handler = this }), "модель")
            {
                ApiUrl = "http://wire.test/v1/chat/completions",
                Retry = RetryPolicy.None,
            };
    }

    private static readonly ModelCapabilities Capabilities = new()
    {
        ToolCalling = false, Images = false, Audio = false, StructuredOutput = false, Streaming = false,
    };

    private static ModelAsk Ask() => new()
    {
        Role = Role,
        Messages = [ModelKit.Text(MessageRole.User, "вопрос")],
        ToolMode = ToolMode.None,
    };

    private static LLMMessage[] Messages() => [new LLMMessage(LLMMessage.UserRole, "вопрос")];

    /// <summary>Вход: что делает вызывающий с проводом, на котором записывается тело.</summary>
    public sealed record Entry(string Name, Func<Wire, Task> Call)
    {
        public override string ToString() => Name;
    }

    public static TheoryData<Entry> Entries() => new()
    {
        new("контракт", w => ModelPort.Fixed(new LLMBase(w.Api()), Capabilities).AskAsync(Ask())),
        new("контракт, начальные new(Unset)", w => ModelPort.Fixed(new LLMBase(w.Api()), Capabilities, new GenerateSettings(GenerateSettings.Unset)).AskAsync(Ask())),
        new("контракт над ChatLLMApi", w => ModelPort.Fixed(w.Api(), Capabilities).AskAsync(Ask())),
        new("контракт, начальные ProviderDefaults()", w => ModelPort.Fixed(new LLMBase(w.Api()), Capabilities, GenerateSettings.ProviderDefaults()).AskAsync(Ask())),
        new("контракт, начальные With()", w => ModelPort.Fixed(new LLMBase(w.Api()), Capabilities, GenerateSettings.With()).AskAsync(Ask())),
        new("AsLlmClient, null", w => ModelPort.Fixed(new LLMBase(w.Api()), Capabilities).AsLlmClient(Role).SendAsync(Messages(), null!)),
        new("AsLlmClient, ProviderDefaults()", w => ModelPort.Fixed(new LLMBase(w.Api()), Capabilities).AsLlmClient(Role).SendAsync(Messages(), GenerateSettings.ProviderDefaults())),
        new("AsLlmClient, текст", w => ModelPort.Fixed(new LLMBase(w.Api()), Capabilities).AsLlmClient(Role).SendAsync("вопрос")),
        new("LLMBase, null", w => ((ILLMClient)new LLMBase(w.Api())).SendFullAsync(Messages(), null!)),
        new("ChatLLMApi, null", w => w.Api().SendWithContextAsync(Messages(), null)),
        new("ChatLLMApi как ILLMClient, null", w => ((ILLMClient)w.Api()).SendFullAsync(Messages(), null)),
    };

    [Theory]
    [MemberData(nameof(Entries))]
    public async Task EveryEntryWithoutSettings_SendsOnlyModelAndMessages(Entry entry)
    {
        var wire = new Wire();

        await entry.Call(wire);

        Assert.Equal(NothingSet, Assert.Single(wire.Bodies));
    }

    /// <summary>Тело запроса подсчета токенов несет только модель и сообщения: <c>SendDataLLM</c> без настроек.</summary>
    [Fact]
    public void SendDataWithoutSettings_HasNoGenerationFields()
    {
        var data = new SendDataLLM("модель");

        Assert.Null(data.Temperature);
        Assert.Null(data.TopP);
        Assert.Null(data.TopK);
        Assert.Null(data.RepetitionPenalty);
        Assert.Null(data.MinTokens);
        Assert.Null(data.MaxTokens);
    }

    /// <summary>
    /// Над матрицей мост и путь контракта шлют одно тело. Незаданный предел ответа по решению 2 этапа 1 занимает
    /// предел ячейки при допуске (проверка окна), а провайдеру не уходит.
    /// </summary>
    [Fact]
    public async Task OverMatrix_BridgeAndContract_SendOneBody()
    {
        ModelMatrix matrix = ModelMatrix.Load(MatrixKit.Json);
        var wire = new Wire();
        // Провод отвечает моделью «модель»: проверка подмены модели к этому тесту не относится.
        IModelPort port = ModelPort.Routed(
            matrix, _ => ModelPort.Fixed(new LLMBase(wire.Api()), Capabilities), new RoutingOptions { CheckSubstitution = false });

        await port.AskAsync(Ask());
        await port.AsLlmClient(Role).SendAsync(Messages(), null!);
        await port.AsLlmClient(Role).SendAsync(Messages(), GenerateSettings.ProviderDefaults());

        Assert.Equal(3, wire.Bodies.Count);
        Assert.All(wire.Bodies, body => Assert.Equal(NothingSet, body));
    }
}
