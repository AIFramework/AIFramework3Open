using System.Net;
using System.Text;
using AI.LLM.Clients.Base;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Infrastructure.Http;
using AI.LLM.Infrastructure.Resilience;

namespace AI.LLM.UnitTests.Fakes;

/// <summary>
/// Провод с записью: настоящий <see cref="ProviderHttpClient"/> над обработчиком, который запоминает тело каждого
/// запроса байт в байт и отвечает коротким потоком SSE.
/// </summary>
public sealed class WireCapture : HttpMessageHandler
{
    /// <summary>Тела запросов по порядку.</summary>
    public List<string> Bodies { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Bodies.Add(request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
        const string sse = "data: {\"choices\":[{\"delta\":{\"content\":\"ok\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sse, Encoding.UTF8, "text/event-stream") };
    }

    /// <summary>Клиент модели на этом проводе.</summary>
    public ChatLLMApi Api() =>
        new(new ProviderHttpClient(new ProviderHttpClientOptions { Handler = this }), "модель")
        {
            ApiUrl = "http://wire.test/v1/chat/completions",
            Retry = RetryPolicy.None,
        };

    /// <summary>Тело запроса «вопрос» с настройками <paramref name="settings"/>.</summary>
    public static async Task<string> BodyOf(GenerateSettings? settings)
    {
        var wire = new WireCapture();
        await wire.Api().SendWithContextAsync([LLMMessage.CreateMessage(Roles.User, "вопрос")], settings!);
        return wire.Bodies.Single();
    }
}
