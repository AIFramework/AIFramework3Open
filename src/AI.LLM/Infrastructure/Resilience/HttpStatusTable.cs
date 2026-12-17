#nullable enable

using System.Globalization;
using System.Net;

namespace AI.LLM.Infrastructure.Resilience;

/// <summary>Что значит код ответа для вызывающего модель.</summary>
public enum StatusMeaning
{
    /// <summary>Не задано.</summary>
    Unknown = 0,

    /// <summary>Сеть или срок: запрос до модели не дошел или не дождался ответа (408).</summary>
    Network,

    /// <summary>Предел частоты запросов (429).</summary>
    RateLimit,

    /// <summary>Нет доступа: ключ, права, баланс (401, 402, 403).</summary>
    Access,

    /// <summary>Поставщик отказал в запросе: модель не найдена, запрос неверен или слишком велик.</summary>
    Refusal,

    /// <summary>Прочее, в том числе сбой сервера (5xx).</summary>
    Other,
}

/// <summary>Решение по коду ответа: что он значит, лечится ли повтором, винит ли ключ и как сказать человеку.</summary>
/// <param name="Meaning">Что значит код.</param>
/// <param name="Transient">Временный сбой: повтор может помочь.</param>
/// <param name="Key">Отказ по ключу (в карантин пула ключей); <see langword="null"/> — ключ ни при чем.</param>
/// <param name="Text">Для человека, без кода: код дописывает тот, кто показывает.</param>
public sealed record StatusRule(StatusMeaning Meaning, bool Transient, KeyFailure? Key, string Text);

/// <summary>
/// Одна таблица кодов ответа поставщика модели (реестр № 196). Ее читают правило повторов
/// (<see cref="RetryPolicy.IsTransient"/>), пул ключей (<see cref="ApiKeyPool.FailureOf"/>), ошибка запроса
/// (<c>LlmRequestException</c>) и порт модели (<c>ModelTranslation.FailureOf</c>). Прежде у каждого было свое
/// правило, и новый код нужно было не забыть в четырех местах.
/// </summary>
/// <remarks>Новый код — новая строка <see cref="Rows"/>.</remarks>
public static class HttpStatusTable
{
    private const string Rejected = "Сервер модели отклонил запрос";

    /// <summary>Строки таблицы: известные коды.</summary>
    private static readonly Dictionary<int, StatusRule> Rows = new()
    {
        [400] = new(StatusMeaning.Refusal, false, null, Rejected),
        [401] = new(StatusMeaning.Access, false, KeyFailure.Unauthorized, "Сервер модели отклонил ключ"),
        [402] = new(StatusMeaning.Access, false, KeyFailure.Payment, "Не хватает средств на счёте у поставщика модели"),
        [403] = new(StatusMeaning.Access, false, KeyFailure.Unauthorized, "Сервер модели отклонил ключ"),
        [404] = new(StatusMeaning.Refusal, false, null, "Модель или адрес сервера не найдены"),
        [408] = new(StatusMeaning.Network, true, null, Rejected),
        [409] = new(StatusMeaning.Refusal, false, null, Rejected),
        [413] = new(StatusMeaning.Refusal, false, null, Rejected),
        [422] = new(StatusMeaning.Refusal, false, null, Rejected),
        [425] = new(StatusMeaning.Other, true, null, Rejected),
        [429] = new(StatusMeaning.RateLimit, true, KeyFailure.RateLimit, "Поставщик модели ограничил частоту запросов"),
        [451] = new(StatusMeaning.Refusal, false, null, Rejected),
    };

    /// <summary>
    /// Слова, которыми поставщики называют ошибку вместо кода (регистр не важен): код, с которым поставщик отдает
    /// это слово в ответе HTTP. OpenAI пишет слово в <c>error.code</c> или <c>error.type</c>, Anthropic — в
    /// <c>error.type</c>, Google — в <c>error.status</c>. Новое слово — новая строка.
    /// </summary>
    private static readonly Dictionary<string, int> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["invalid_request_error"] = 400,
        ["context_length_exceeded"] = 400,
        ["invalid_api_key"] = 401,
        // OpenAI отдает это слово с кодом 429, но это кончившийся счет, а не частота: повтор не поможет.
        ["insufficient_quota"] = 402,
        ["model_not_found"] = 404,
        ["rate_limit_exceeded"] = 429,
        ["server_error"] = 500,

        ["authentication_error"] = 401,
        ["permission_error"] = 403,
        ["not_found_error"] = 404,
        ["request_too_large"] = 413,
        ["rate_limit_error"] = 429,
        ["api_error"] = 500,
        ["overloaded_error"] = 529,

        ["INVALID_ARGUMENT"] = 400,
        ["UNAUTHENTICATED"] = 401,
        ["PERMISSION_DENIED"] = 403,
        ["NOT_FOUND"] = 404,
        ["RESOURCE_EXHAUSTED"] = 429,
        ["INTERNAL"] = 500,
        ["UNAVAILABLE"] = 503,
        ["DEADLINE_EXCEEDED"] = 504,
    };

    /// <summary>
    /// Причины конца ответа (<c>finish_reason</c>), которые значат отказ: код, которым такой отказ сообщается. Новая
    /// причина — новая строка.
    /// </summary>
    private static readonly Dictionary<string, int> FinishFailures = new(StringComparer.OrdinalIgnoreCase)
    {
        // Генерация у поставщика сорвалась на полпути (OpenRouter): как сбой сервера за посредником, повтор может помочь.
        ["error"] = 502,
        // Фильтр содержимого остановил ответ: отказ, повтор того же запроса не поможет.
        ["content_filter"] = 451,
    };

    /// <summary>Любой код 5xx: сбой сервера, временный.</summary>
    private static readonly StatusRule ServerFailure = new(StatusMeaning.Other, true, null, "Сервер модели не справился с запросом");

    /// <summary>Прочий код: отказ без повтора.</summary>
    private static readonly StatusRule OtherRefusal = new(StatusMeaning.Other, false, null, Rejected);

    /// <summary>Решение по коду ответа.</summary>
    /// <param name="status">Код ответа.</param>
    /// <returns>Строка таблицы; для незнакомого кода — 5xx как сбой сервера, прочие как отказ без повтора.</returns>
    public static StatusRule Of(HttpStatusCode status)
    {
        int code = (int)status;
        if (Rows.TryGetValue(code, out StatusRule? rule))
            return rule;
        return code >= 500 ? ServerFailure : OtherRefusal;
    }

    /// <summary>Код ошибки по ее имени у поставщика: слово из таблицы или число строкой.</summary>
    /// <param name="name">Слово (<c>rate_limit_exceeded</c>, <c>overloaded_error</c>, <c>RESOURCE_EXHAUSTED</c>) или число.</param>
    /// <returns>Код 4xx–5xx; <see langword="null"/>: слово незнакомо или число не код ошибки.</returns>
    public static HttpStatusCode? StatusOf(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        string trimmed = name.Trim();
        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            return number is >= 400 and <= 599 ? (HttpStatusCode)number : null;
        return Names.TryGetValue(trimmed, out int code) ? (HttpStatusCode)code : null;
    }

    /// <summary>Код отказа по причине конца ответа.</summary>
    /// <param name="finishReason">Причина конца (<c>finish_reason</c>).</param>
    /// <returns>Код отказа; <see langword="null"/>: причина — обычный конец ответа или незнакома.</returns>
    public static HttpStatusCode? StatusOfFinish(string? finishReason) =>
        finishReason != null && FinishFailures.TryGetValue(finishReason.Trim(), out int code) ? (HttpStatusCode)code : null;
}
