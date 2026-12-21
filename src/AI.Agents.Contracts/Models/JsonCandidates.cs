using System.Text.Json;
using System.Text.RegularExpressions;

namespace AI.Agents.Contracts.Models;

/// <summary>
/// Единственный извлекатель JSON из ответа модели: снимает рассуждение <c>&lt;think&gt;…&lt;/think&gt;</c> и ограды
/// Markdown, затем отдает кандидатов по порядку. Что из кандидатов годится, решает проверка схемы
/// (<see cref="ResponseSchema"/>), а не извлекатель: он ничего не чинит и не достраивает.
/// </summary>
public static partial class JsonCandidates
{
    /// <summary>Текст без рассуждения в <c>&lt;think&gt;</c> и, если есть ограда <c>```</c>, — содержимое первой ограды.</summary>
    /// <param name="text">Ответ модели.</param>
    /// <returns>Очищенный текст; пустая строка, если текста нет.</returns>
    public static string StripWrapping(string? text)
    {
        string plain = Think().Replace(text ?? "", "").Trim();
        Match fence = Fence().Match(plain);
        return fence.Success ? fence.Groups["body"].Value.Trim() : plain;
    }

    /// <summary>
    /// Кандидаты по порядку: весь очищенный текст, затем каждый сбалансированный <c>{…}</c> или <c>[…]</c> в нем, затем
    /// такие же фрагменты в тексте вне ограды. Скобки внутри строк JSON не считаются; повторы убраны.
    /// </summary>
    /// <param name="text">Ответ модели.</param>
    /// <returns>Разобранные кандидаты; пусто — JSON в ответе нет.</returns>
    public static IReadOnlyList<JsonElement> Extract(string? text)
    {
        string inner = StripWrapping(text);
        string outer = Think().Replace(text ?? "", "");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var found = new List<JsonElement>();
        foreach (string piece in Pieces(inner, wholeFirst: true).Concat(Pieces(outer, wholeFirst: false)))
            if (seen.Add(piece) && TryParse(piece) is { } value)
                found.Add(value);
        return found;
    }

    private static IEnumerable<string> Pieces(string text, bool wholeFirst)
    {
        if (wholeFirst && text.Length > 0)
            yield return text;
        for (int start = 0; start < text.Length; start++)
        {
            if (text[start] is not ('{' or '['))
                continue;
            int end = BalancedEnd(text, start);
            if (end < 0)
                continue;
            string piece = text[start..(end + 1)];
            yield return piece;
            if (TryParse(piece) != null)
                start = end; // разобранный фрагмент целиком — следующий кандидат после него
        }
    }

    /// <summary>Конец сбалансированного фрагмента с <paramref name="start"/>; -1 — не закрыт.</summary>
    private static int BalancedEnd(string text, int start)
    {
        int depth = 0;
        bool inString = false;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                if (c == '\\')
                    i++;
                else if (c == '"')
                    inString = false;
                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '{' or '[':
                    depth++;
                    break;
                case '}' or ']':
                    if (--depth == 0)
                        return i;
                    break;
            }
        }

        return -1;
    }

    private static JsonElement? TryParse(string piece)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(piece);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null; // не JSON — не кандидат; отказ решает проверка схемы, когда кандидатов нет
        }
    }

    [GeneratedRegex(@"<think>[\s\S]*?</think>", RegexOptions.IgnoreCase)]
    private static partial Regex Think();

    [GeneratedRegex(@"```[^\n`]*\n(?<body>[\s\S]*?)```")]
    private static partial Regex Fence();
}
