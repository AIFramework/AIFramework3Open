using AI.LLM.Clients.Base;
using AI.LLM.Clients.OpenRouter;

namespace AI.LLM.Services.LLM;

/// <summary>
/// LLM на базе OpenRouter клиента
/// </summary>
[Obsolete("LLMBase с адресом OpenRouter. Форма контракта — IModelPort (AI.Agents.Contracts.Models); порт над клиентом — ModelPort.Fixed(new OpenRouterModelApi(apiKey, model), capabilities) (AI.Agents.Interop.Models). Удаление в 5.0.")]
public class LLMWithOpenRouterClient : LLMBase
{
    /// <summary>
    /// LLM на базе OpenRouter клиента
    /// </summary>
    /// <param name="settingsLLM">Настройки LLM</param>
    public LLMWithOpenRouterClient(LLMOptions settingsLLM)
        : base(Init(settingsLLM), settingsLLM) { }

    // Инициализация для конструктора
    private static ChatLLMApi Init(LLMOptions openRouterSettings)
    {
        OpenRouterModelApi client = new OpenRouterModelApi(
            apiKey: openRouterSettings.ApiKey,
            modelName: openRouterSettings.ModelName,
            prompt: openRouterSettings.SystemPrompt
            );

        // Применяем провайдера если указан
        if (openRouterSettings.PreferredProvider != null)
            client.PreferredProvider = openRouterSettings.PreferredProvider;

        return client;
    }
}
