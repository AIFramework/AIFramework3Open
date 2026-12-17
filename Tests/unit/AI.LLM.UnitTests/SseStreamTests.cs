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

    /// <summary>
    /// E13: ошибка поставщика внутри потока (кадр с полем <c>error</c>) — отказ сервера с его кодом и текстом
    /// (<see cref="LlmRequestException"/>), как у ответа с кодом ошибки. Прежде текст терялся («генерация не
    /// завершилась корректно» или «без данных»), а 429 внутри потока не видели ни повторы, ни пул ключей.
    /// </summary>
    [Theory]
    [InlineData("""{"error":{"code":502,"message":"Upstream provider failed"},"choices":[{"delta":{"content":""},"finish_reason":"error"}]}""", 502, "Upstream provider failed", true)]
    [InlineData("""{"error":{"message":"Rate limited","code":429}}""", 429, "Rate limited", true)]
    [InlineData("""{"error":{"message":"No credits","code":402}}""", 402, "No credits", false)]
    [InlineData("""{"error":{"message":"bad tool schema","code":"invalid_request_error"}}""", 400, "bad tool schema", false)]
    [InlineData("""{"error":{"message":"strange","code":"something_new"}}""", null, "strange", false)]
    [InlineData("""{"error":"overloaded"}""", null, "overloaded", false)]
    public async Task ErrorInsideStream_IsProviderFailureWithCodeAndText(string frame, int? code, string text, bool retryable)
    {
        string body = SseWire.Frames(SseWire.Content("Нача"), frame);

        var error = await Assert.ThrowsAsync<LlmRequestException>(() => SseWire.Ask(new SseWire().Then(body).Api()));

        Assert.Equal(code, (int?)error.StatusCode);
        Assert.Contains(text, error.Message, StringComparison.Ordinal);
        Assert.Equal(retryable, error.IsRetryable);
    }

    /// <summary>
    /// Хвост № 195: поставщики называют ошибку в потоке словом, а не числом (OpenAI — <c>error.code</c>, Anthropic —
    /// <c>error.type</c>, Google — <c>error.status</c>), или пишут число строкой. Прежде такая ошибка теряла код и в
    /// порту становилась сбоем сети; теперь у слова тот код, который поставщик отдает с ним в ответе HTTP.
    /// </summary>
    [Theory]
    [InlineData("""{"error":{"code":"invalid_request_error","message":"m"}}""", 400)]
    [InlineData("""{"error":{"code":"context_length_exceeded","message":"m"}}""", 400)]
    [InlineData("""{"error":{"code":"invalid_api_key","message":"m"}}""", 401)]
    [InlineData("""{"error":{"code":"insufficient_quota","message":"m"}}""", 402)]
    [InlineData("""{"error":{"code":"model_not_found","message":"m"}}""", 404)]
    [InlineData("""{"error":{"code":"rate_limit_exceeded","message":"m"}}""", 429)]
    [InlineData("""{"error":{"code":"server_error","message":"m"}}""", 500)]
    [InlineData("""{"error":{"code":"RATE_LIMIT_EXCEEDED","message":"m"}}""", 429)]
    [InlineData("""{"error":{"code":"429","message":"m"}}""", 429)]
    [InlineData("""{"error":{"code":" 503 ","message":"m"}}""", 503)]
    [InlineData("""{"type":"error","error":{"type":"invalid_request_error","message":"m"}}""", 400)]
    [InlineData("""{"type":"error","error":{"type":"authentication_error","message":"m"}}""", 401)]
    [InlineData("""{"type":"error","error":{"type":"permission_error","message":"m"}}""", 403)]
    [InlineData("""{"type":"error","error":{"type":"not_found_error","message":"m"}}""", 404)]
    [InlineData("""{"type":"error","error":{"type":"request_too_large","message":"m"}}""", 413)]
    [InlineData("""{"type":"error","error":{"type":"rate_limit_error","message":"m"}}""", 429)]
    [InlineData("""{"type":"error","error":{"type":"api_error","message":"m"}}""", 500)]
    [InlineData("""{"type":"error","error":{"type":"overloaded_error","message":"m"}}""", 529)]
    [InlineData("""{"error":{"status":"INVALID_ARGUMENT","message":"m"}}""", 400)]
    [InlineData("""{"error":{"status":"UNAUTHENTICATED","message":"m"}}""", 401)]
    [InlineData("""{"error":{"status":"PERMISSION_DENIED","message":"m"}}""", 403)]
    [InlineData("""{"error":{"status":"NOT_FOUND","message":"m"}}""", 404)]
    [InlineData("""{"error":{"status":"RESOURCE_EXHAUSTED","message":"m"}}""", 429)]
    [InlineData("""{"error":{"status":"INTERNAL","message":"m"}}""", 500)]
    [InlineData("""{"error":{"status":"UNAVAILABLE","message":"m"}}""", 503)]
    [InlineData("""{"error":{"status":"DEADLINE_EXCEEDED","message":"m"}}""", 504)]
    [InlineData("""{"error":{"code":"99","message":"m"}}""", null)]
    [InlineData("""{"error":{"code":"","message":"m"}}""", null)]
    [InlineData("""{"error":{"type":"error","message":"m"}}""", null)]
    public void ErrorNameInsideStream_HasStatusOfItsName(string frame, int? code)
    {
        LlmRequestException? error = LlmRequestException.FromStreamFrame(frame);

        Assert.NotNull(error);
        Assert.Equal(code, (int?)error.StatusCode);
    }

    /// <summary>Число в поле кода главнее слова: слово только подсказывает код, если числа нет.</summary>
    [Fact]
    public void ErrorNumberInsideStream_WinsOverName()
    {
        LlmRequestException? error = LlmRequestException.FromStreamFrame(
            """{"error":{"code":503,"status":"RESOURCE_EXHAUSTED","type":"rate_limit_error","message":"m"}}""");

        Assert.Equal(503, (int?)error?.StatusCode);
    }

    /// <summary>
    /// Хвост № 195: <c>finish_reason</c> «error» или «content_filter» без поля <c>error</c> — отказ поставщика со своим
    /// кодом. Прежде оба считались обрывом связи: запрос повторялся, порт видел <c>Network</c>, а повтор отказа
    /// фильтра содержимого ничего не дает.
    /// </summary>
    [Theory]
    [InlineData("error", 502, true)]
    [InlineData("ERROR", 502, true)]
    [InlineData("content_filter", 451, false)]
    public async Task FinishReasonFailure_IsProviderFailureWithItsCode(string reason, int code, bool retryable)
    {
        var wire = new SseWire().Then(SseWire.Frames(SseWire.Content("Нача"), SseWire.Content("", reason)));

        var error = await Assert.ThrowsAsync<LlmRequestException>(() => SseWire.Ask(wire.Api()));

        Assert.Equal(code, (int?)error.StatusCode);
        Assert.Equal(retryable, error.IsRetryable);
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("error", 2)]
    [InlineData("content_filter", 1)]
    public async Task FinishReasonFailure_IsRetriedOnlyWhenRetryCanHelp(string reason, int calls)
    {
        var wire = new SseWire()
            .Then(SseWire.Frames(SseWire.Content("Нача"), SseWire.Content("", reason)))
            .Then(SseWire.Frames(SseWire.Content("Готово", "stop")));
        ChatLLMApi api = wire.Api();
        api.Retry = AI.LLM.Infrastructure.Resilience.RetryPolicy.Default with { MaxAttempts = 2, InitialDelay = TimeSpan.Zero };

        Exception? error = await Record.ExceptionAsync(() => SseWire.Ask(api));

        Assert.Equal(calls, wire.Calls);
        Assert.Equal(calls == 1, error is LlmRequestException);
    }

    /// <summary>Обычные причины конца отказом не становятся.</summary>
    [Theory]
    [InlineData("stop")]
    [InlineData("length")]
    [InlineData("tool_calls")]
    [InlineData(null)]
    [InlineData("")]
    public void OrdinaryFinishReason_IsNoFailure(string? reason)
    {
        Assert.Null(AI.LLM.Infrastructure.Resilience.HttpStatusTable.StatusOfFinish(reason));
    }

    [Fact]
    public async Task ErrorInsideStream_ReachesStreamConsumerAfterReceivedFrames()
    {
        string body = SseWire.Frames(SseWire.Content("Нача"), """{"error":{"message":"Rate limited","code":429}}""");
        var chunks = new List<string>();

        var error = await Assert.ThrowsAsync<LlmRequestException>(async () =>
        {
            await foreach (LLMStreamChunk chunk in new SseWire().Then(body).Api().SendWithContextStreamAsync(
                [AI.LLM.Core.Models.Common.Messages.LLMMessage.CreateMessage(AI.LLM.Core.Models.Common.Messages.Roles.User, "вопрос")]))
                chunks.Add(chunk.Content);
        });

        Assert.Equal(["Нача"], chunks);
        Assert.Equal(429, (int?)error.StatusCode);
    }

    [Fact]
    public async Task RateLimitInsideStream_IsRetriedLikeHttp429()
    {
        var wire = new SseWire()
            .Then(SseWire.Frames("""{"error":{"message":"Rate limited","code":429}}"""))
            .Then(SseWire.Frames(SseWire.Content("Готово", "stop")));
        ChatLLMApi api = wire.Api();
        api.Retry = AI.LLM.Infrastructure.Resilience.RetryPolicy.Default with { MaxAttempts = 2, InitialDelay = TimeSpan.Zero };

        ChatCompletionsResponse response = await SseWire.Ask(api);

        Assert.Equal("Готово", response.Choices[0].Message.Content?.ToString());
        Assert.Equal(2, wire.Calls);
    }

    /// <summary>
    /// E14: зацикливание — один и тот же кадр подряд не меньше 300 раз и не меньше 2000 символов повторенного
    /// текста. Прежде хватало 300 кадров любой длины, и линия таблицы Markdown из 300 «-» обрывала ответ.
    /// </summary>
    [Theory]
    [InlineData("-", 300)]
    [InlineData("-", 1000)]
    [InlineData("---", 500)]
    [InlineData(" ", 1999)]
    public async Task RepeatedShortFrames_UnderLoopText_AreNotALoop(string frame, int times)
    {
        string body = SseWire.Frames([.. Enumerable.Repeat(SseWire.Content(frame), times), SseWire.Content("|", "stop")]);

        ChatCompletionsResponse response = await SseWire.Ask(new SseWire().Then(body).Api());

        Assert.Equal(string.Concat(Enumerable.Repeat(frame, times)) + "|", response.Choices[0].Message.Content?.ToString());
    }

    [Theory]
    [InlineData("-", 2000)]
    [InlineData("повтор, ", 300)]
    public async Task RepeatedFrames_OverLoopText_AreALoop(string frame, int times)
    {
        string body = SseWire.Frames([.. Enumerable.Repeat(SseWire.Content(frame), times), SseWire.Content("|", "stop")]);

        var error = await Assert.ThrowsAsync<LlmRequestException>(() => SseWire.Ask(new SseWire().Then(body).Api()));

        Assert.Contains("зацикл", error.Message, StringComparison.Ordinal);
    }
}
