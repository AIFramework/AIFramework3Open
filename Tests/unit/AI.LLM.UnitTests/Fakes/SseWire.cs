using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AI.LLM.API.LLMAPI;
using AI.LLM.Clients.Base;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Core.Models.Common.Responses;
using AI.LLM.Infrastructure.Http;
using AI.LLM.Infrastructure.Resilience;

namespace AI.LLM.UnitTests.Fakes;

/// <summary>
/// Провод SSE для тестов разбора потока: тело ответа задается текстом, паузы между частями — временем. Ответы
/// выдаются по порядку, на каждый запрос — следующий.
/// </summary>
internal sealed class SseWire : IWebAPIClient
{
    private readonly Queue<Func<HttpResponseMessage>> _responses = new();

    /// <summary>Сколько запросов отправлено.</summary>
    public int Calls { get; private set; }

    /// <inheritdoc/>
    public AuthenticationHeaderValue Authentication { get; set; } = null!;

    /// <summary>Ответ 200 с телом потока одной частью.</summary>
    public SseWire Then(string body) => Then([(TimeSpan.Zero, body)]);

    /// <summary>Ответ 200 с телом потока частями, перед каждой — пауза.</summary>
    public SseWire Then(IReadOnlyList<(TimeSpan Pause, string Text)> parts)
    {
        _responses.Enqueue(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new PausedStream(parts)) });
        return this;
    }

    /// <summary>Тело потока из кадров <c>data:</c>, каждый — отдельное событие, в конце <c>[DONE]</c>.</summary>
    public static string Frames(params string[] json) =>
        string.Concat(json.Select(j => "data: " + j + "\n\n")) + "data: [DONE]\n\n";

    /// <summary>Кадр с текстом и, если задан, причиной конца.</summary>
    public static string Content(string text, string? finish = null) =>
        "{\"choices\":[{\"delta\":{\"content\":" + System.Text.Json.JsonSerializer.Serialize(text) + "}"
        + (finish == null ? "" : ",\"finish_reason\":\"" + finish + "\"") + "}]}";

    /// <summary>Клиент на этом проводе без повторов: каждый сбой виден первым же запросом.</summary>
    public ChatLLMApi Api(IdleTimeoutSettings? idle = null) =>
        new(this, "модель") { IdleTimeoutSettings = idle ?? IdleTimeoutSettings.Default, Retry = RetryPolicy.None };

    /// <summary>Собранный ответ.</summary>
    public static Task<ChatCompletionsResponse> Ask(ChatLLMApi api) =>
        api.SendWithContextAsync([LLMMessage.CreateMessage(Roles.User, "вопрос")]);

    /// <summary>Кадры по мере прихода.</summary>
    public static async Task<List<LLMStreamChunk>> Stream(ChatLLMApi api)
    {
        var chunks = new List<LLMStreamChunk>();
        await foreach (LLMStreamChunk chunk in api.SendWithContextStreamAsync([LLMMessage.CreateMessage(Roles.User, "вопрос")]))
            chunks.Add(chunk);
        return chunks;
    }

    /// <inheritdoc/>
    public Task<HttpResponseMessage> PostAsJsonAsync(string apiUrl, SendDataLLM sendData, CancellationToken? concelationToken = default)
    {
        Calls++;
        return Task.FromResult(_responses.Dequeue()());
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    /// <summary>Поток, который отдает части по очереди и перед каждой молчит заданное время.</summary>
    private sealed class PausedStream(IReadOnlyList<(TimeSpan Pause, string Text)> parts) : Stream
    {
        private int _part;
        private byte[] _current = [];
        private int _position;
        private bool _paused;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (_position >= _current.Length)
            {
                if (_part >= parts.Count)
                    return 0;
                if (!_paused)
                {
                    _paused = true;
                    if (parts[_part].Pause > TimeSpan.Zero)
                        await Task.Delay(parts[_part].Pause, cancellationToken).ConfigureAwait(false);
                }

                _current = Encoding.UTF8.GetBytes(parts[_part].Text);
                _position = 0;
                _part++;
                _paused = false;
            }

            int count = Math.Min(buffer.Length, _current.Length - _position);
            _current.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
