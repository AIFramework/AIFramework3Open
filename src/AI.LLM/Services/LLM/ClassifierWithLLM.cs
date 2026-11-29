using AI.LLM.Clients.Base;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Core.Models.Common.Responses;
using System.Text.RegularExpressions;
using AI.Statistics;

namespace AI.LLM.Services.LLM;

/// <summary>
/// Классификатор на базе LLM с использованием вероятностей токенов.
/// </summary>
/// <remarks>
/// Устарел: ходит мимо порта модели (без повторов, цены и плательщика хоста), а сбой сообщает исключением. Замена —
/// <c>AI.Agents.Interop.Models.ModelClassifier</c> поверх <c>IModelPort</c>; переход со старой настройки —
/// <c>ModelClassifier.FromChatApi</c>. Вероятностей классов у замены нет.
/// </remarks>
[Obsolete("Используйте AI.Agents.Interop.Models.ModelClassifier поверх IModelPort (переход — ModelClassifier.FromChatApi): " +
          "итог со статусом отличает сбой от ответа без класса и несет расход.")]
public class ClassifierWithLLM
{
    /// <summary>
    /// Апи для отправки запросов на LLM по стандарту OpenAI (также поддерживается DeepSeek, VLLM, OpenRouter, Replicate и тп.)
    /// </summary>
    public ChatLLMApi ChatLLMApi { get; set; }

    protected HashSet<string> TokenValues { get; set; } // Разрешённые токены (case-insensitive после очистки)

    protected int ClTokenPosition { get; set; } // Позиция токена класса в генерируемом выводе

    public string ClPrompt { get; set; } = "{{input_text}}"; // Шаблон промпта

    public string AnswerStart { get; set; } = "";

    public bool CleanTokens { get; set; } = true; // Флаг для очистки токенов от пунктуации

    /// <summary>
    /// Предел ответа в токенах; <c>null</c> — ровно до токена класса. Рассуждающим моделям (gpt-oss, qwen3,
    /// DeepSeek-R1) нужен запас: рассуждение расходует тот же предел, и с одним токеном ответ приходит пустым.
    /// </summary>
    public int? AnswerTokens { get; set; }

    /// <summary>
    /// Конструктор по умолчанию.
    /// </summary>
    public ClassifierWithLLM() { }

    /// <summary>
    /// Конструктор с параметрами.
    /// </summary>
    /// <param name="chatLLMApi">API для LLM.</param>
    /// <param name="tokenValues">Разрешённые значения токенов (null для дефолтных 0-9).</param>
    /// <param name="clTokenPosition">Позиция токена класса (должна быть >= 0).</param>
    public ClassifierWithLLM(ChatLLMApi chatLLMApi, IEnumerable<string> tokenValues = null, int clTokenPosition = 0)
    {
        if (clTokenPosition < 0) throw new ArgumentException("clTokenPosition must be >= 0.");

        ChatLLMApi = chatLLMApi ?? throw new ArgumentNullException(nameof(chatLLMApi));
        TokenValues = tokenValues == null
            ? GetBaseTokenCls()
            : new HashSet<string>(tokenValues.Select(t => ClearStr(t).ToLower()), StringComparer.OrdinalIgnoreCase);
        ClTokenPosition = clTokenPosition;
    }

    /// <summary>
    /// Асинхронный метод классификации текста.
    /// </summary>
    /// <param name="inputText">Текст для классификации.</param>
    /// <param name="topk">Количество топ-вариантов logprobs (default=10).</param>
    /// <param name="genTemperature">Температура генерации LLM (default=0.2 для детерминизма).</param>
    /// <param name="softmaxTemperature">Температура для softmax (default=5.0 для стандартного поведения).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список классов с вероятностями, отсортированный по убыванию.</returns>
    public async Task<List<ClassifyData>> TextClassifyAsync(string inputText, int topk = 10, double genTemperature = 0.2, double softmaxTemperature = 5.0, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(inputText)) throw new ArgumentException("inputText cannot be null or empty.");

        // Экранирование плейсхолдера для безопасности
        string inputSafe = inputText.Replace("{{input_text}}", "[input_text]");
        string inputWithPrompt = ClPrompt.Replace("{{input_text}}", inputSafe);

        GenerateSettings generateSettings = new GenerateSettings()
        {
            Temperature = genTemperature,
            MinTokens = AnswerTokens == null ? ClTokenPosition + 1 : null,
            MaxTokens = AnswerTokens ?? ClTokenPosition + 1,
            LogProbs = true,
            TopLogprobs = topk
        };

        try
        {
            // Пустое начало ответа не отправляется: часть поставщиков отвергает пустое сообщение ассистента.
            var llmAnswer = string.IsNullOrEmpty(AnswerStart)
                ? await ChatLLMApi.SendWithoutContextAsync(inputWithPrompt, generateSettings, cancellationToken)
                : await ChatLLMApi.SendWithoutContextWithStartAsync(inputWithPrompt, AnswerStart, generateSettings, cancellationToken);
            
            if (llmAnswer.Choices == null || llmAnswer.Choices.Count == 0)
                throw new InvalidOperationException("LLM returned no choices.");
            
            var llmAnswerText = llmAnswer.Choices[0];
            
            List<TopLogprob> logProbs = llmAnswerText.Logprobs?.Content != null && ClTokenPosition < llmAnswerText.Logprobs.Content.Count
                ? llmAnswerText.Logprobs.Content[ClTokenPosition].TopLogprobs ?? []
                : [];

            // Вычисление softmax
            var classifyDatas = Softmax(logProbs, softmaxTemperature);

            // Вероятностей нет (сервер их не отдаёт) или на позиции класса не он — класс по тексту ответа:
            // первое разрешённое слово, так что «2», «2.» и «Ответ: 2» дают один класс.
            if (classifyDatas.Count == 0)
            {
                string content = llmAnswerText.Message?.Content?.ToString() ?? string.Empty;
                string token = Regex.Matches(content, @"[a-zA-Zа-яА-ЯёЁ0-9]+").Select(m => m.Value)
                    .FirstOrDefault(word => TokenValues.Contains(word)) ?? content.Trim();
                classifyDatas = Softmax([new TopLogprob { Token = token, Logprob = 0 }], softmaxTemperature);
            }

            // Сортировка по вероятности descending
            classifyDatas.Sort((a, b) => b.Prob.CompareTo(a.Prob));

            return classifyDatas;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Error during LLM classification.", ex);
        }
    }

    /// <summary>
    /// Очистка строки от пунктуации и пробелов (trim)
    /// </summary>
    /// <param name="str"></param>
    /// <returns></returns>
    private string ClearStr(string str)
    {
        if (string.IsNullOrEmpty(str))
            return string.Empty;

        // Удаляем все символы кроме английских/русских букв и цифр с начала и конца
        return Regex.Replace(str, @"^[^a-zA-Zа-яА-ЯёЁ0-9]+|[^a-zA-Zа-яА-ЯёЁ0-9]+$", "").ToLower();
    }

    // Дефолтные токены (0-9 для шкалы)
    private HashSet<string> GetBaseTokenCls() => new HashSet<string>(Enumerable.Range(0, 10).Select(i => i.ToString()), StringComparer.OrdinalIgnoreCase);

    // Softmax с фильтрацией и объединением
    private List<ClassifyData> Softmax(List<TopLogprob> topLogprobs, double temperature)
    {
        if (temperature <= 0) throw new ArgumentException("softmaxTemperature must be > 0.");

        // Логиты logprob / T; дубликаты токена объединяются суммой вероятностей — log-sum-exp логитов.
        // Нормировка — канон ядра StatUtils.Softmax: максимум вычитается. Прежде экспоненты брались напрямую,
        // и при малой температуре все обнулялись — результат был пустым.
        var logits = topLogprobs
            .Select(lp => (Token: CleanTokens ? ClearStr(lp.Token) : lp.Token.ToLower(), Logit: lp.Logprob / temperature))
            .Where(t => !string.IsNullOrEmpty(t.Token) && TokenValues.Contains(t.Token))
            .GroupBy(t => t.Token)
            .Select(g => (Token: g.Key, Logit: StatUtils.LogSumExp(g.Select(t => t.Logit).ToArray())))
            .ToList();

        if (logits.Count == 0) return new List<ClassifyData>(); // Нет валидных токенов

        double[] probabilities = StatUtils.Softmax(logits.Select(t => t.Logit).ToArray());

        return logits.Select((t, i) => new ClassifyData { ClToken = t.Token, Prob = probabilities[i] }).ToList();
    }
}

/// <summary>
/// Данные классификации.
/// </summary>
public class ClassifyData
{
    /// <summary>
    /// Токен класса.
    /// </summary>
    public string ClToken { get; set; }

    /// <summary>
    /// Вероятность (0-1).
    /// </summary>
    public double Prob { get; set; }
}