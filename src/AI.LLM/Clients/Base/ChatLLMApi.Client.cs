using AI.LLM.Core.Abstractions;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Core.Models.Common.Responses;

namespace AI.LLM.Clients.Base;

/// <summary>
/// Проводной клиент как <see cref="ILLMClient"/>: порт (<c>ModelPort.Fixed</c>) и построители агентов берут его
/// без прослойки <c>LLMBase</c>. Настройки уходят как заданы: незаданное (<see langword="null"/>) провайдеру не
/// отправляется, объект вызывающего не меняется (<see cref="Validate"/> работает с копией).
/// </summary>
public partial class ChatLLMApi : ILLMClient
{
    Task<string> ILLMClient.SendAsync(string text, GenerateSettings generateSettings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Текст запроса не может быть пустым.", nameof(text));
        return SendWithoutContextTextAsync(text, generateSettings, cancellationToken);
    }

    Task<string> ILLMClient.SendAsync(IEnumerable<LLMMessage> messages, GenerateSettings generateSettings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return SendWithContextTextAsync(messages, generateSettings, cancellationToken);
    }

    Task<ChatCompletionsResponse> ILLMClient.SendFullAsync(
        IEnumerable<LLMMessage> messages, GenerateSettings generateSettings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return SendWithContextAsync(messages, generateSettings, null, cancellationToken);
    }

    Task<ChatCompletionsResponse> ILLMClient.SendFullAsync(
        IEnumerable<LLMMessage> messages, GenerateSettings generateSettings, Action<LLMStreamChunk> onChunk,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return SendWithContextAsync(messages, generateSettings, onChunk, cancellationToken);
    }
}
