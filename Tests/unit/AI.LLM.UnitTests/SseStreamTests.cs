using AI.LLM.Clients.Base;
using AI.LLM.Core.Models.Common.Responses;
using AI.LLM.Infrastructure.Http;
using AI.LLM.UnitTests.Fakes;
using Xunit;

namespace AI.LLM.UnitTests;

/// <summary>
/// Разбор потока SSE (реестр № 195, волна 8): каждая проверка — класс случаев, на которых поток прежде терялся
/// молча, падал целиком или обрывался раньше заданного срока.
/// </summary>
public sealed class SseStreamTests
{
    /// <summary>
    /// E6: срок молчания сервера один — из <see cref="IdleTimeoutSettings"/>. Прежде поверх него стоял свой
    /// неизменяемый срок чтения строки 60 с: настройка 120 с при молчании 65 с обрывала поток на 60-й секунде.
    /// </summary>
    [Theory]
    [InlineData(120)]
    [InlineData(65)]
    [InlineData(30)]
    public void LineIdleLimit_IsTheIdleSetting(int seconds)
    {
        ChatLLMApi api = new SseWire().Api(IdleTimeoutSettings.FromSeconds(seconds));

        Assert.Equal(TimeSpan.FromSeconds(seconds), api.LineIdleLimit);
    }

    [Fact]
    public void LineIdleLimit_IdleWatchOff_NoLineLimit()
    {
        Assert.Equal(Timeout.InfiniteTimeSpan, new SseWire().Api(IdleTimeoutSettings.Disabled).LineIdleLimit);
    }

    [Fact]
    public async Task ServerSilentWithinIdle_AnswerArrives()
    {
        var wire = new SseWire().Then([(TimeSpan.Zero, ": hi\n\n"), (TimeSpan.FromSeconds(1.5), SseWire.Frames(SseWire.Content("поздно", "stop")))]);

        ChatCompletionsResponse response = await SseWire.Ask(wire.Api(IdleTimeoutSettings.FromSeconds(4)));

        Assert.Equal("поздно", response.Choices[0].Message.Content?.ToString());
    }

    [Fact]
    public async Task ServerSilentLongerThanIdle_FailsAsNoResponse()
    {
        var wire = new SseWire().Then([(TimeSpan.Zero, ": hi\n\n"), (TimeSpan.FromSeconds(4), SseWire.Frames(SseWire.Content("поздно", "stop")))]);

        var error = await Assert.ThrowsAsync<LlmRequestException>(() => SseWire.Ask(wire.Api(IdleTimeoutSettings.FromSeconds(1))));

        Assert.Null(error.StatusCode);
        Assert.Contains("1", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// E11: событие SSE — все строки <c>data:</c> до пустой строки, склеенные через перевод строки (спецификация
    /// SSE, HTML Living Standard, 9.2.6). Прежде каждая строка разбиралась отдельным JSON, и событие из
    /// нескольких строк терялось молча.
    /// </summary>
    public static TheoryData<string> MultiLineEvents() => new()
    {
        // JSON разбит на две строки data:
        "data: {\"choices\":[{\"delta\":\n" + "data: {\"content\":\"Привет\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n",
        // три строки, без пробела после двоеточия, перевод строки \r\n
        "data:{\"choices\":\r\ndata:[{\"delta\":{\"content\":\"Привет\"},\r\ndata:\"finish_reason\":\"stop\"}]}\r\n\r\ndata:[DONE]\r\n\r\n",
        // между строками события — комментарий и поле id, они событие не рвут
        "data: {\"choices\":[{\"delta\":\n: keep-alive\nid: 7\ndata: {\"content\":\"Привет\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n",
        // последнее событие без пустой строки в конце потока
        "data: {\"choices\":[{\"delta\":\ndata: {\"content\":\"Привет\"},\"finish_reason\":\"stop\"}]}",
    };

    [Theory]
    [MemberData(nameof(MultiLineEvents))]
    public async Task MultiLineEvent_IsOneFrame(string body)
    {
        ChatCompletionsResponse response = await SseWire.Ask(new SseWire().Then(body).Api());

        Assert.Equal("Привет", response.Choices[0].Message.Content?.ToString());
    }

    [Fact]
    public async Task OneLineEvents_StayOneFramePerEvent()
    {
        List<LLMStreamChunk> chunks = await SseWire.Stream(new SseWire().Then(SseWire.Frames(SseWire.Content("При"), SseWire.Content("вет", "stop"))).Api());

        Assert.Equal(["При", "вет"], chunks.Select(c => c.Content));
    }

    /// <summary>
    /// E12: <c>null</c> (или не число) в числовом поле кадра — «нет данных», а не обрыв всего потока. Прежде
    /// <c>GetInt32</c> на <c>null</c> бросал <see cref="InvalidOperationException"/>, ловился только
    /// <c>JsonException</c>, и пропадал уже полученный текст.
    /// </summary>
    public static TheoryData<string> NullNumbers() => new()
    {
        """{"choices":[],"usage":{"prompt_tokens":null,"completion_tokens":5,"total_tokens":null}}""",
        """{"choices":[],"usage":{"prompt_tokens":7,"completion_tokens":5,"prompt_tokens_details":{"cached_tokens":null}}}""",
        """{"choices":[],"usage":{"prompt_tokens":7,"completion_tokens":5,"completion_tokens_details":{"reasoning_tokens":null}}}""",
        """{"choices":[],"usage":{"prompt_tokens":"7","completion_tokens":5}}""",
        """{"choices":[{"delta":{"tool_calls":[{"index":null,"id":"c1","type":"function","function":{"name":"lookup","arguments":"{}"}}]}}]}""",
        """{"choices":[{"delta":{"tool_calls":[{"index":0,"id":null,"type":null,"function":{"name":null,"arguments":null}}]}}]}""",
        """{"choices":[{"delta":{"images":[{"type":"image_url","index":null,"image_url":{"url":"data:image/png;base64,AA=="}}]}}]}""",
    };

    [Theory]
    [MemberData(nameof(NullNumbers))]
    public async Task NullNumber_IsNoData_StreamSurvives(string frame)
    {
        string body = SseWire.Frames(SseWire.Content("Привет"), frame, SseWire.Content("!", "stop"));

        ChatCompletionsResponse response = await SseWire.Ask(new SseWire().Then(body).Api());

        Assert.Equal("Привет!", response.Choices[0].Message.Content?.ToString());
    }

    [Fact]
    public async Task UsageNumbers_AreRead_NullsAreZero()
    {
        string body = SseWire.Frames(
            SseWire.Content("Привет", "stop"),
            """{"choices":[],"usage":{"prompt_tokens":7,"completion_tokens":5,"total_tokens":null,"prompt_tokens_details":{"cached_tokens":null}}}""");

        Usage usage = (await SseWire.Ask(new SseWire().Then(body).Api())).Usage;

        Assert.Equal<int[]>([7, 5, 0, 0], [usage.PromptTokens, usage.CompletionTokens, usage.TotalTokens, usage.CachedTokens]);
    }
}
