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
}
