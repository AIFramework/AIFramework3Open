using System.Net;
using AI.Agents.Contracts.Models;
using AI.Agents.Interop.Models;
using AI.LLM.Clients.Base;
using AI.LLM.Infrastructure.Resilience;
using Xunit;

namespace AI.Agents.Interop.Tests.Models;

/// <summary>
/// Одна таблица кодов ответа (реестр № 196, L8, волна 8): повторимость, вина ключа, вид сбоя порта и текст для
/// человека по коду читаются из <see cref="HttpStatusTable"/>. Прежде их решали четыре своих правила
/// (<c>RetryPolicy.IsTransient</c>, <c>ApiKeyPool.FailureOf</c>, <c>ModelTranslation.FailureOf</c>,
/// <c>LlmRequestException.FromResponse</c>), и новый код нужно было не забыть в каждом.
/// </summary>
public sealed class StatusTableTests
{
    public static TheoryData<int> AllCodes()
    {
        var data = new TheoryData<int>();
        for (int code = 100; code <= 599; code++)
            data.Add(code);
        return data;
    }

    [Theory]
    [MemberData(nameof(AllCodes))]
    public void EveryConsumer_ReadsTheTable(int code)
    {
        var status = (HttpStatusCode)code;
        StatusRule rule = HttpStatusTable.Of(status);
        LlmRequestException error = LlmRequestException.FromResponse(status, "{}", null);

        Assert.Equal(rule.Transient, RetryPolicy.IsTransient(status));
        Assert.Equal(rule.Key, ApiKeyPool.FailureOf(status));
        Assert.Equal(rule.Transient, error.IsRetryable);
        Assert.StartsWith(rule.Text + " (" + code + ")", error.Message, StringComparison.Ordinal);
        Assert.Equal(rule.Meaning switch
        {
            StatusMeaning.Network => LlmFailure.Network,
            StatusMeaning.RateLimit => LlmFailure.RateLimit,
            StatusMeaning.Access => LlmFailure.Access,
            StatusMeaning.Refusal => LlmFailure.ProviderRefusal,
            _ => LlmFailure.Other,
        }, ModelTranslation.FailureOf(error));
    }

    /// <summary>Строки таблицы — прежние решения всех четырех правил: сведение поведения не меняет.</summary>
    [Theory]
    [InlineData(400, StatusMeaning.Refusal, false, null, "Сервер модели отклонил запрос")]
    [InlineData(401, StatusMeaning.Access, false, KeyFailure.Unauthorized, "Сервер модели отклонил ключ")]
    [InlineData(402, StatusMeaning.Access, false, KeyFailure.Payment, "Не хватает средств на счёте у поставщика модели")]
    [InlineData(403, StatusMeaning.Access, false, KeyFailure.Unauthorized, "Сервер модели отклонил ключ")]
    [InlineData(404, StatusMeaning.Refusal, false, null, "Модель или адрес сервера не найдены")]
    [InlineData(408, StatusMeaning.Network, true, null, "Сервер модели отклонил запрос")]
    [InlineData(409, StatusMeaning.Refusal, false, null, "Сервер модели отклонил запрос")]
    [InlineData(413, StatusMeaning.Refusal, false, null, "Сервер модели отклонил запрос")]
    [InlineData(422, StatusMeaning.Refusal, false, null, "Сервер модели отклонил запрос")]
    [InlineData(425, StatusMeaning.Other, true, null, "Сервер модели отклонил запрос")]
    [InlineData(429, StatusMeaning.RateLimit, true, KeyFailure.RateLimit, "Поставщик модели ограничил частоту запросов")]
    [InlineData(451, StatusMeaning.Refusal, false, null, "Сервер модели отклонил запрос")]
    [InlineData(418, StatusMeaning.Other, false, null, "Сервер модели отклонил запрос")]
    [InlineData(500, StatusMeaning.Other, true, null, "Сервер модели не справился с запросом")]
    [InlineData(502, StatusMeaning.Other, true, null, "Сервер модели не справился с запросом")]
    [InlineData(503, StatusMeaning.Other, true, null, "Сервер модели не справился с запросом")]
    [InlineData(599, StatusMeaning.Other, true, null, "Сервер модели не справился с запросом")]
    public void Rows_AreTheFormerDecisions(int code, StatusMeaning meaning, bool transient, KeyFailure? key, string text)
    {
        Assert.Equal(new StatusRule(meaning, transient, key, text), HttpStatusTable.Of((HttpStatusCode)code));
    }

    /// <summary>
    /// Срок <c>Retry-After</c> сверяется с пределом политики того, кто повторяет: прежде всегда с
    /// <c>RetryPolicy.Default.MaxRetryAfter</c> (60 с), и у клиента со своей политикой (предел 5 мин) 429 с
    /// <c>Retry-After: 120</c> выходил неповторимым, хотя его политика такой срок ждет.
    /// </summary>
    [Theory]
    [InlineData(30, 60, true)]
    [InlineData(120, 60, false)]
    [InlineData(120, 300, true)]
    [InlineData(600, 300, false)]
    public void RetryAfter_IsComparedWithCallersPolicy(int waitSeconds, int policyLimitSeconds, bool retryable)
    {
        var header = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(waitSeconds));
        RetryPolicy policy = RetryPolicy.Default with { MaxRetryAfter = TimeSpan.FromSeconds(policyLimitSeconds) };

        LlmRequestException error = LlmRequestException.FromResponse(HttpStatusCode.TooManyRequests, "{}", header, null, policy);

        Assert.Equal(retryable, error.IsRetryable);
        Assert.Equal(retryable, policy.ShouldRetry(FailureKind.Transient, RepeatSafety.Safe, 1, error.RetryAfter));
    }

    [Fact]
    public async Task ChatLLMApi_PassesItsOwnPolicy()
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{}") };
        response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
        var api = new ChatLLMApi(new OneResponse(response), "модель")
        {
            Retry = RetryPolicy.Default with { MaxAttempts = 1, MaxRetryAfter = TimeSpan.FromMinutes(5) },
        };

        var error = await Assert.ThrowsAsync<LlmRequestException>(() =>
            api.SendWithContextAsync([AI.LLM.Core.Models.Common.Messages.LLMMessage.CreateMessage(AI.LLM.Core.Models.Common.Messages.Roles.User, "вопрос")]));

        Assert.True(error.IsRetryable);
    }

    private sealed class OneResponse(HttpResponseMessage response) : AI.LLM.Infrastructure.Http.IWebAPIClient
    {
        public System.Net.Http.Headers.AuthenticationHeaderValue Authentication { get; set; } = null!;

        public Task<HttpResponseMessage> PostAsJsonAsync(string apiUrl, AI.LLM.API.LLMAPI.SendDataLLM sendData, CancellationToken? concelationToken = default) =>
            Task.FromResult(response);

        public void Dispose()
        {
        }
    }
}
