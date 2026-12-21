namespace AI.Agents.Contracts.Models;

/// <summary>
/// Показной текст сбоя: одна фраза на код <see cref="LlmFailure"/> и публичное имя модели. Сырой текст провайдера и
/// маршрутизатора (настоящие id, имена у провайдера) живет в <see cref="LlmAnswer.FailureDetail"/>.
/// </summary>
public static class LlmFailureTexts
{
    private static readonly Dictionary<LlmFailure, string> Phrases = new()
    {
        [LlmFailure.Unknown] = "сбой без кода",
        [LlmFailure.ContextOverflow] = "запрос не помещается в окно контекста",
        [LlmFailure.RateLimit] = "превышен предел частоты запросов",
        [LlmFailure.ProviderRefusal] = "провайдер отказал в ответе",
        [LlmFailure.Access] = "нет доступа к модели",
        [LlmFailure.Network] = "нет связи с провайдером",
        [LlmFailure.Cancelled] = "запрос отменен",
        [LlmFailure.Other] = "сбой при вызове модели",
        [LlmFailure.InvalidOutput] = "ответ не того вида",
        [LlmFailure.Stalled] = "модель перестала отвечать",
        [LlmFailure.UnknownMode] = "такого режима вызова нет в книге моделей",
        [LlmFailure.RoleUnavailable] = "роль недоступна в этом режиме",
        [LlmFailure.SchemaViolation] = "ответ не подошел схеме",
        [LlmFailure.UndeclaredTaskKind] = "вид задачи не объявлен в книге моделей",
    };

    /// <summary>Текст сбоя для человека: «Модель FractalGPT: превышен предел частоты запросов».</summary>
    /// <param name="failure">Код сбоя.</param>
    /// <param name="model">Публичная модель; <see langword="null"/> — модель не выбрана или неизвестна.</param>
    /// <exception cref="ArgumentOutOfRangeException">У кода нет фразы: новый код — новая строка таблицы.</exception>
    public static string For(LlmFailure failure, ShownModel? model)
    {
        if (!Phrases.TryGetValue(failure, out string? phrase))
            throw new ArgumentOutOfRangeException(nameof(failure), failure, "У кода сбоя нет фразы для человека.");
        return model == null ? char.ToUpperInvariant(phrase[0]) + phrase[1..] : $"Модель {model.Name}: {phrase}";
    }
}
