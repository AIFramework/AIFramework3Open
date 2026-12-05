using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace AI.NLP;

/// <summary>
/// Стандартизация текста
/// </summary>
[Serializable]
public static class TextStandard
{
    /// <summary>
    /// Длинный кусок base64 (не короче 40 знаков алфавита base64, с цифрой, строчной и заглавной буквой, по желанию
    /// с префиксом data:…;base64,) — данные, а не текст: нормализация его не трогает (решение Д16).
    /// </summary>
    private static readonly Regex Base64Chunk = new(
        @"(?<![A-Za-z0-9+/])(?:data:[\w/+.-]+;base64,)?(?=[A-Za-z0-9+/]*\d)(?=[A-Za-z0-9+/]*[a-z])(?=[A-Za-z0-9+/]*[A-Z])[A-Za-z0-9+/]{40,}={0,2}(?![A-Za-z0-9+/=])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    ///  Стандартизация входного текста
    /// </summary>
    /// <remarks>
    /// Длинные куски base64 остаются как есть, остальной текст нормализуется (прежде любое вхождение слова «base64»
    /// отключало нормализацию всего текста, и слова на стыке строк склеивались — ошибка Т1).
    /// </remarks>
    /// <param name="input">Входной текст</param>
    /// <param name="isLower">Переводить ли текст в нижний регистр</param>
    public static string Normalize(string input, bool isLower = true)
    {
        if (input == null)
            return string.Empty;

        var sb = new StringBuilder(input.Length);
        int start = 0;

        foreach (Match chunk in Base64Chunk.Matches(input))
        {
            _ = sb.Append(NormalizePlain(input[start..chunk.Index], isLower)).Append(' ').Append(chunk.Value).Append(' ');
            start = chunk.Index + chunk.Length;
        }

        _ = sb.Append(NormalizePlain(input[start..], isLower));

        return CollapseSpaces(sb.ToString());
    }

    private static string NormalizePlain(string input, bool isLower)
    {
        string output = isLower ? input.ToLower() : input;
        output = output.Replace("\r", "");
        output = output.Replace("\t", " ").Replace("\n", " ");
        output = output.Replace("!", ".").Replace("?", ".");
        output = output.Replace("—", "-").Replace("--", "-").Replace("ё", "е");

        while (output.Contains(".."))
            output = output.Replace("..", ".");

        return output;
    }

    private static string CollapseSpaces(string text)
    {
        var sb = new StringBuilder(text.Length);
        bool prevSpace = true;

        foreach (char ch in text)
        {
            if (ch == ' ')
            {
                if (!prevSpace) _ = sb.Append(' ');
                prevSpace = true;
            }
            else
            {
                _ = sb.Append(ch);
                prevSpace = false;
            }
        }

        return sb.ToString().TrimEnd(' ');
    }

    /// <summary>
    /// Оставляет знаки, которые принимает <paramref name="keep"/>; любой другой знак — граница слова (пробел), а не
    /// склейка соседей: «ключ/значение» — два слова, «3.14» — два (ошибка Т2). Куски base64 — не слова, они выпадают.
    /// </summary>
    private static string Keep(string normalized, Func<char, bool> keep)
    {
        var sb = new StringBuilder(normalized.Length);
        int start = 0;

        foreach (Match chunk in Base64Chunk.Matches(normalized))
        {
            AppendKept(sb, normalized, start, chunk.Index, keep);
            _ = sb.Append(' ');
            start = chunk.Index + chunk.Length;
        }

        AppendKept(sb, normalized, start, normalized.Length, keep);

        return CollapseSpaces(sb.ToString());
    }

    private static void AppendKept(StringBuilder sb, string text, int from, int to, Func<char, bool> keep)
    {
        for (int i = from; i < to; i++)
            _ = sb.Append(keep(text[i]) ? text[i] : ' ');
    }

    /// <summary>
    /// В запросе остаются только буквы, цифры и знаки пробела; прочие знаки становятся пробелом
    /// </summary>
    /// <param name="input">Входной текст</param>
    /// <param name="isLower">Переводить ли в нижний регистр</param>
    public static string OnlyCharsAndDigit(string input, bool isLower = true) => Keep(Normalize(input, isLower), char.IsLetterOrDigit);

    /// <summary>
    /// В запросе остаются только буквы и знаки пробела; прочие знаки становятся пробелом
    /// </summary>
    /// <param name="input">Входной текст</param>
    /// <param name="isLower">Переводить ли в нижний регистр</param>
    public static string OnlyChars(string input, bool isLower = true) => Keep(Normalize(input, isLower), char.IsLetter);

    /// <summary>
    /// В запросе остаются только русские буквы и знаки пробела; прочие знаки становятся пробелом
    /// </summary>
    /// <param name="input">Входной текст</param>
    public static string OnlyRusChars(string input) => Keep(Normalize(input), IsRusLeter);

    private static bool IsRusLeter(char ch)
    {
        return ch >= 'а' && ch <= 'я';
    }

    /// <summary>
    /// Удаляет повторы слов (идущие подряд)
    /// </summary>
    /// <param name="input">Входной текст</param>
    public static string NoDoubleWord(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        StringBuilder stringBuilder = new StringBuilder(input.Length);
        string[] strs = input.Split(' ');
        string oldWord = null;

        for (int i = 0; i < strs.Length; i++)
        {
            if (!string.Equals(strs[i], oldWord, StringComparison.Ordinal))
            {
                if (stringBuilder.Length > 0) _ = stringBuilder.Append(' ');
                _ = stringBuilder.Append(strs[i]);
                oldWord = strs[i];
            }
        }

        return stringBuilder.ToString();
    }

    /// <summary>
    /// Выдает множество слов
    /// </summary>
    /// <param name="input">Входной текст</param>
    /// <param name="preprocessingString">Обработчик текста</param>
    /// <param name="preprocessingWord">Обработчик слов</param>
    /// <param name="appendWord">Добавалять ли слово в список</param>
    /// <returns></returns>
    public static HashSet<string> GetWords(string input, Func<string, string> preprocessingString, Func<string, string> preprocessingWord, Func<string, bool> appendWord)
    {
        HashSet<string> set = new HashSet<string>();
        string[] words = preprocessingString(input).Split(' ');

        for (int i = 0; i < words.Length; i++)
        {
            // set.Contains(words[i]) здесь избыточен: HashSet.Add сам обработает дубликат.
            // Но сохраняем прежнюю семантику: appendWord получает сырое слово, в множестве — обработанное.
            if (appendWord(words[i]))
                _ = set.Add(preprocessingWord(words[i]));
        }

        return set;
    }

    /// <summary>
    /// Сходство текстов на базе множеств
    /// </summary>
    public static double SimTextDice(HashSet<string> set1, HashSet<string> set2)
    {
        if (set1.Count == 0 && set2.Count == 0) return 0;

        // Итерируем по меньшему множеству для минимума вызовов Contains.
        HashSet<string> small = set1.Count <= set2.Count ? set1 : set2;
        HashSet<string> big = ReferenceEquals(small, set1) ? set2 : set1;

        double sim = 0;
        foreach (var item in small)
            if (big.Contains(item)) sim++;

        return 2 * sim / (set1.Count + set2.Count);
    }

    /// <summary>
    /// Асимvетричное сходство текстов на базе множеств
    /// </summary>
    public static double SimTextDiceAsymmetric(HashSet<string> main, HashSet<string> set)
    {
        if (main.Count == 0) return 0;

        double sim = 0;
        foreach (var item in main)
            if (set.Contains(item)) sim++;

        return sim / main.Count;
    }
}
