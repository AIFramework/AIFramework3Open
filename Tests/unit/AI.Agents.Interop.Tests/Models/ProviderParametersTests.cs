using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AI.Agents.Contracts.Models;
using AI.Agents.Interop.Models;
using AI.LLM.API.LLMAPI;
using AI.LLM.Clients.Base;
using AI.LLM.Clients.DeepSeek;
using AI.LLM.Clients.GoogleAIStudio;
using AI.LLM.Clients.OpenAI;
using AI.LLM.Clients.OpenRouter;
using AI.LLM.Clients.Perplexity;
using AI.LLM.Clients.VLLM;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Infrastructure.Http;
using AI.LLM.Services.LLM;
using Xunit;

namespace AI.Agents.Interop.Tests.Models;

/// <summary>
/// E1 (волна 8): провайдеру уходят только те параметры выборки и длины, которые задал вызывающий. Прежде запрос
/// через контракт без настроек уходил с <c>max_tokens 3012, top_k 20, min_tokens 8, repetition_penalty 1.05,
/// temperature 0.1, top_p 0.95</c> из конструктора <see cref="GenerateSettings"/>, и ответ молча обрезался.
/// </summary>
public sealed class ProviderParametersTests
{
    /// <summary>Поля тела запроса, которые подставлял конструктор настроек.</summary>
    private static readonly string[] Sampling = ["temperature", "top_p", "top_k", "min_tokens", "max_tokens", "repetition_penalty"];

    private const string Key = "test-key-0000";

    /// <summary>Каждый клиент провайдера; новый клиент вносится сюда (проверяет <see cref="EveryProviderIsListed"/>).</summary>
    private static readonly Dictionary<string, Func<ChatLLMApi>> Providers = new()
    {
        [nameof(ChatLLMApi)] = () => new ChatLLMApi(new RecordingWeb(), "m"),
        [nameof(OpenRouterModelApi)] = () => new OpenRouterModelApi(Key, "m"),
        [nameof(ChatGptApi)] = () => new ChatGptApi(Key, "m"),
        [nameof(DeepSeekApi)] = () => new DeepSeekApi(Key, "m"),
        [nameof(DeepSeekModelApi)] = () => new DeepSeekModelApi(Key, "m"),
        [nameof(GoogleAIStudioApi)] = () => new GoogleAIStudioApi(Key, "m"),
        [nameof(PerplexityModelApi)] = () => new PerplexityModelApi(Key, "m"),
        [nameof(VLLMClient)] = () => new VLLMClient("m", "", "http://localhost:8000", Key),
    };

    public static TheoryData<string> ProviderNames => [.. Providers.Keys];

    private static ModelAsk Ask() => ModelKit.Ask(ModelKit.Text(MessageRole.User, "q"));

    private static JsonElement Body(string provider, GenerateSettings settings) =>
        JsonDocument.Parse(Providers[provider]().GetSendDataAsync("q", settings).GetJson()).RootElement;

    private static string[] SamplingIn(JsonElement body) =>
        [.. Sampling.Where(name => body.TryGetProperty(name, out _))];

    [Fact]
    public void EveryProviderIsListed()
    {
        string[] clients = [.. typeof(ChatLLMApi).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ChatLLMApi).IsAssignableFrom(t))
            .Select(t => t.Name)
            .Order(StringComparer.Ordinal)];

        Assert.Equal(clients, Providers.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(ProviderNames))]
    public void AskWithoutSettings_SendsNoSamplingOrLength(string provider) =>
        Assert.Empty(SamplingIn(Body(provider, Ask().ToSettings())));

    [Theory]
    [MemberData(nameof(ProviderNames))]
    public void AskWithSettings_SendsExactlyWhatWasSet(string provider)
    {
        JsonElement body = Body(provider, (Ask() with { Temperature = 0.4, MaxTokens = 100 }).ToSettings());

        Assert.Equal(["temperature", "max_tokens"], SamplingIn(body));
        Assert.Equal(0.4, body.GetProperty("temperature").GetDouble());
        Assert.Equal(100, body.GetProperty("max_tokens").GetInt32());
    }

    [Theory]
    [MemberData(nameof(ProviderNames))]
    public void PortSettingsWithoutSampling_AddNothing(string provider)
    {
        GenerateSettings port = GenerateSettings.ProviderDefaults();
        port.IncludeUsage = true;
        port.TopP = 0.5;

        JsonElement body = Body(provider, Ask().ToSettings(port));

        Assert.Equal(["top_p"], SamplingIn(body));
        Assert.True(body.TryGetProperty("usage", out _));
    }

    /// <summary>Прямой пользователь AI.LLM: конструктор настроек ведет себя как прежде (решение: не менять молча).</summary>
    [Fact]
    public void OldConstructor_KeepsItsValues()
    {
#pragma warning disable CS0618 // проверяется сам устаревший конструктор
        var settings = new GenerateSettings();
#pragma warning restore CS0618

        Assert.Equal((0.1, 0.95, 20, 8, 3012, 1.05),
            (settings.Temperature, settings.TopP, settings.TopK, settings.MinTokens, settings.MaxTokens, settings.RepetitionPenalty));
    }

    [Fact]
    public void ProviderDefaults_SetsNothing()
    {
        GenerateSettings settings = GenerateSettings.ProviderDefaults();

        Assert.Equal(6, Sampling.Length);
        Assert.Null(settings.Temperature);
        Assert.Null(settings.TopP);
        Assert.Null(settings.TopK);
        Assert.Null(settings.MinTokens);
        Assert.Null(settings.MaxTokens);
        Assert.Null(settings.RepetitionPenalty);
    }

    /// <summary>Настоящий путь: порт над клиентом, запрос через сеть (подставную), тело — то, что ушло.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Port_SendsNothingUnset_AndLengthStopReachesCallerAsTruncated(bool streaming)
    {
        var web = new RecordingWeb { FinishReason = "length" };
        IModelPort port = ModelPort.Fixed(new LLMBase(new ChatLLMApi(web, "m")), ModelKit.Capabilities(streaming));

        LlmAnswer answer = streaming ? await FinalOf(port.StreamAsync(Ask())) : await port.AskAsync(Ask());

        Assert.Empty(SamplingIn(JsonDocument.Parse(Assert.Single(web.Bodies)).RootElement));
        Assert.Equal(LlmStatus.Truncated, answer.Status);
        Assert.Equal("ответ", answer.Text);
    }

    [Fact]
    public async Task Port_NormalStop_IsOk()
    {
        var web = new RecordingWeb { FinishReason = "stop" };

        LlmAnswer answer = await ModelPort.Fixed(new LLMBase(new ChatLLMApi(web, "m")), ModelKit.Capabilities()).AskAsync(Ask());

        Assert.Equal(LlmStatus.Ok, answer.Status);
    }

    private static async Task<LlmAnswer> FinalOf(IAsyncEnumerable<LlmChunk> frames)
    {
        LlmChunk? last = null;
        await foreach (LlmChunk frame in frames)
            last = frame;
        return Assert.IsType<LlmChunk.Final>(last).Answer;
    }

    /// <summary>Сеть без сети: запоминает тело запроса и отвечает потоком SSE с заданной причиной конца.</summary>
    private sealed class RecordingWeb : IWebAPIClient
    {
        public List<string> Bodies { get; } = [];

        public string FinishReason { get; init; } = "stop";

        public AuthenticationHeaderValue Authentication { get; set; } = null!;

        public Task<HttpResponseMessage> PostAsJsonAsync(string apiUrl, SendDataLLM sendData, CancellationToken? concelationToken = default)
        {
            Bodies.Add(sendData.GetJson());
            string sse =
                "data: {\"model\":\"m\",\"choices\":[{\"delta\":{\"content\":\"ответ\"}}]}\n\n" +
                $"data: {{\"model\":\"m\",\"choices\":[{{\"delta\":{{}},\"finish_reason\":\"{FinishReason}\"}}]}}\n\n" +
                "data: [DONE]\n\n";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sse, Encoding.UTF8, "text/event-stream"),
            });
        }

        public void Dispose()
        {
        }
    }
}
