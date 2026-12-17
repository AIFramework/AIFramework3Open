using System.Text.Json;

namespace AI.LLM.Agents.Orchestration;

/// <summary>Исход приемки шага.</summary>
public enum StepVerdictKind
{
    /// <summary>Не задан; читается как «не принято».</summary>
    Unknown = 0,

    /// <summary>Явный положительный вердикт: шаг принят.</summary>
    Accepted,

    /// <summary>Явный отрицательный вердикт или пустой ответ шага.</summary>
    Rejected,

    /// <summary>Вердикт не разобран: пустой ответ модели, не одно слово «да» или «нет», мусор.</summary>
    Unparsed,

    /// <summary>Проверять нечем: у шага нет ни критерия готовности, ни описания.</summary>
    NotChecked,

    /// <summary>
    /// Приемка выключена (<see cref="NoStepAcceptance"/>): шаг идет дальше без проверки. Это не «принят» — исход
    /// говорит, что проверки не было, и вызывающий видит это в итоге шага.
    /// </summary>
    Skipped,
}

/// <summary>
/// Вердикт приемки шага: исход, причина для человека и откуда он взят. Принят только
/// <see cref="StepVerdictKind.Accepted"/>; любой другой исход, в том числе незнакомый, — «не принято».
/// </summary>
/// <param name="Kind">Исход.</param>
/// <param name="Reason">Причина: что ответила модель или почему проверки не было.</param>
/// <param name="FromText">
/// Вердикт разобран из свободного текста — объявленный запасной путь, когда модель не отвечает по схеме.
/// </param>
public sealed record StepVerdict(StepVerdictKind Kind, string Reason, bool FromText = false)
{
    /// <summary>Поле вердикта в ответе по схеме.</summary>
    public const string VerdictField = "verdict";

    /// <summary>Поле причины в ответе по схеме.</summary>
    public const string ReasonField = "reason";

    /// <summary>Схема ответа модели приемки: <c>{"verdict": "yes" | "no", "reason": "…"}</c>.</summary>
    public const string Schema =
        """{"type":"object","properties":{"verdict":{"type":"string","enum":["yes","no"]},"reason":{"type":"string"}},"required":["verdict","reason"],"additionalProperties":false}""";

    /// <summary>Слова вердикта: одно слово ответа — один исход. Новое слово — новая строка.</summary>
    private static readonly Dictionary<string, StepVerdictKind> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["да"] = StepVerdictKind.Accepted,
        ["yes"] = StepVerdictKind.Accepted,
        ["нет"] = StepVerdictKind.Rejected,
        ["no"] = StepVerdictKind.Rejected,
    };

    /// <summary>Знаки, которыми модель обрамляет одно слово: кавычки, выделение, точка.</summary>
    private static readonly char[] Wrapping = [' ', '\t', '\r', '\n', '"', '\'', '«', '»', '*', '_', '`', '.', '!'];

    /// <summary>Шаг принят.</summary>
    public bool IsAccepted => Kind == StepVerdictKind.Accepted;

    /// <summary>
    /// Шаг идет дальше: принят либо приемка выключена (<see cref="StepVerdictKind.Skipped"/>). Любой другой исход —
    /// повтор шага, затем перепланирование.
    /// </summary>
    public bool Passes => Kind is StepVerdictKind.Accepted or StepVerdictKind.Skipped;

    /// <summary>
    /// Разбор ответа модели приемки — единственное место. Ответ по схеме (объект с полем <c>verdict</c>) берется
    /// как есть; иначе текст: принят только ответ из одного слова «да»/«yes», отклонен — «нет»/«no», всё остальное
    /// (пустое, фраза, «да, но не удовлетворяет») — <see cref="StepVerdictKind.Unparsed"/>.
    /// </summary>
    /// <param name="answer">Ответ модели.</param>
    /// <returns>Вердикт с причиной.</returns>
    public static StepVerdict Parse(string answer)
    {
        if (string.IsNullOrWhiteSpace(answer))
            return new StepVerdict(StepVerdictKind.Unparsed, "модель приемки вернула пустой вердикт");

        string text = answer.Trim();
        if (text.StartsWith('{'))
            return FromJson(text);

        string word = text.Trim(Wrapping);
        return Words.TryGetValue(word, out StepVerdictKind kind)
            ? new StepVerdict(kind, $"модель ответила «{word}»", FromText: true)
            : new StepVerdict(StepVerdictKind.Unparsed, $"вердикт не одно слово «да» или «нет»: «{Clip(text)}»", FromText: true);
    }

    private static StepVerdict FromJson(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            string word = root.ValueKind == JsonValueKind.Object
                          && root.TryGetProperty(VerdictField, out JsonElement verdict)
                          && verdict.ValueKind == JsonValueKind.String
                ? verdict.GetString().Trim()
                : null;
            string reason = root.ValueKind == JsonValueKind.Object
                            && root.TryGetProperty(ReasonField, out JsonElement why)
                            && why.ValueKind == JsonValueKind.String
                ? why.GetString()
                : null;

            if (word != null && Words.TryGetValue(word, out StepVerdictKind kind))
                return new StepVerdict(kind, string.IsNullOrWhiteSpace(reason) ? $"модель ответила «{word}»" : reason);

            return new StepVerdict(StepVerdictKind.Unparsed, $"в ответе по схеме нет вердикта yes/no: «{Clip(text)}»");
        }
        catch (JsonException)
        {
            return new StepVerdict(StepVerdictKind.Unparsed, $"ответ похож на JSON, но не разбирается: «{Clip(text)}»");
        }
    }

    private static string Clip(string text) => text.Length <= 200 ? text : text[..200] + "…";
}
