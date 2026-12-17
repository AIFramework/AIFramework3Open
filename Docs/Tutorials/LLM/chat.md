# Чат с LLM через OpenRouter

## Обзор

**AI.LLM** предоставляет унифицированный интерфейс для работы с любыми LLM через
[OpenRouter](https://openrouter.ai/) — прокси-сервис, агрегирующий сотни моделей
(OpenAI, Anthropic, Google, DeepSeek, Meta и др.) под единым API.

## Архитектура

```
Ваше приложение
    └─ IModelPort (ModelPort.Fixed) или ILLMClient
           └─ OpenRouterModelApi (ChatLLMApi)
                  └─ HTTP POST → https://openrouter.ai/api/v1/chat/completions
```

- **`ChatLLMApi`** — базовый класс для всех LLM-клиентов. Реализует OpenAI-совместимый
  протокол: отправка `messages`, разбор SSE-стрима, поддержка `tool_calls`.
- **`OpenRouterModelApi`** — наследник `ChatLLMApi` с предустановленным URL OpenRouter.
- `ChatLLMApi` реализует `ILLMClient`, поэтому его можно отдать агентам и порту напрямую. Прежние обёртки
  `LLMBase`, `LLMWithOpenRouterClient` и их настройки `LLMOptions` устарели (удаление в 5.0).

## Быстрый старт

```csharp
using AI.LLM.Clients.OpenRouter;
using AI.LLM.Core.Abstractions;
using AI.LLM.Core.Models.Common.Requests;

ILLMClient client = new OpenRouterModelApi(apiKey: "sk-or-...", modelName: "google/gemini-2.0-flash-001");

string answer = await client.SendAsync("Что такое нейронная сеть?", GenerateSettings.With(temperature: 0.7));
Console.WriteLine(answer);
```

## Параметры генерации

Класс `GenerateSettings` позволяет тонко настроить генерацию:

| Параметр | Тип | Описание |
|----------|-----|----------|
| `Temperature` | `double?` | Случайность (0.0–2.0) |
| `TopP` | `double?` | Nucleus sampling |
| `MaxTokens` | `int?` | Лимит длины ответа |
| `RepetitionPenalty` | `double?` | Штраф за повторения |
| `Tools` | `List<ToolDefinition>` | Определения функций для tool calling |
| `ResponseFormat` | `ResponseFormat?` | Структурированный вывод (JSON Schema) |

## Поддерживаемые модели

Через OpenRouter доступны сотни моделей. Примеры:

- `google/gemini-2.0-flash-001` — быстрая и бесплатная модель Google
- `deepseek/deepseek-chat-v3-0324` — мощная open-source модель
- `anthropic/claude-sonnet-4` — Claude от Anthropic
- `openai/gpt-4.1-mini` — компактная модель OpenAI

## Стриминг

Для потоковой обработки ответа реализуйте интерфейс `IStreamHandler`:

```csharp
public class MyStreamHandler : IStreamHandler
{
    public Task<string> StartAsync(...) { /* начало стрима */ }
    public Task<bool> SendAsync(...)    { /* очередной чанк */ }
}

// Обработчик потока передается клиенту провайдера (ChatLLMApi).
```

## Провайдеры

OpenRouter позволяет выбрать конкретного провайдера для модели:

```csharp
options.PreferredProvider = new ProviderPreference
{
    Order = ["DeepInfra", "Together"]
};
```

Класс `OpenRouterProviders` содержит справочник рекомендованных провайдеров.
