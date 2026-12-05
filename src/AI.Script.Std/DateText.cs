using System.Globalization;

namespace AI.Script.Std;

/// <summary>
/// Разбор даты из текста, каким её пишут люди и выгружают учётные системы: единственная точка (реестр № 125).
/// </summary>
/// <remarks>
/// Один разбор на всех: <c>date.parse</c>, <c>table.clean</c>, извлечение дат из документов и приведение ответа
/// модели к схеме обязаны читать «03.04.2026» одинаково — третьим апреля. Раньше <c>date.parse</c> читал её
/// четвёртым марта (инвариантная культура), а <c>table.clean</c> — третьим апреля.
/// <para>
/// Порядок: машинная запись ISO, затем русская запись цифрами (день впереди), затем месяц словом
/// («15 марта 2026 г.»), затем общий разбор культуры ru-RU и, последним, инвариантной — для записей вроде
/// «Mar 4, 2026», которые по-русски не читаются вовсе.
/// </para>
/// </remarks>
public static class DateText
{
    private static readonly CultureInfo s_russian = CultureInfo.GetCultureInfo("ru-RU");

    /// <summary>Машинная запись: год впереди, двусмысленности нет.</summary>
    private static readonly string[] s_iso =
    [
        "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss.fff", "yyyy-MM-ddTHH:mm:ss.fffZ",
    ];

    /// <summary>Русская запись цифрами: день впереди. Американский месяц впереди — только когда день больше 12.</summary>
    private static readonly string[] s_digits =
    [
        "dd.MM.yyyy", "d.M.yyyy", "dd.MM.yy", "d.M.yy", "dd.MM.yyyy HH:mm", "dd.MM.yyyy HH:mm:ss",
        "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "MM/dd/yyyy",
    ];

    /// <summary>
    /// Месяцы словом: общее начало всех падежных форм.
    /// </summary>
    /// <remarks>
    /// Длинные начала стоят раньше коротких намеренно: «ма» — это май, но «март» начинается так же, и при
    /// обратном порядке март читался бы маем.
    /// </remarks>
    private static readonly (string Word, int Month)[] s_months =
    [
        ("январ", 1), ("феврал", 2), ("март", 3), ("апрел", 4), ("июн", 6), ("июл", 7),
        ("август", 8), ("сентябр", 9), ("октябр", 10), ("ноябр", 11), ("декабр", 12), ("ма", 5),
    ];

    /// <summary>Разбирает дату; <c>false</c> — текст датой не является.</summary>
    /// <param name="text">Исходный текст.</param>
    /// <param name="value">Разобранная дата.</param>
    public static bool TryParse(string? text, out DateTime value)
    {
        value = default;

        if (string.IsNullOrWhiteSpace(text)) return false;

        string trimmed = text.Trim();

        return DateTime.TryParseExact(trimmed, s_iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)
            || DateTime.TryParseExact(trimmed, s_digits, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)
            || TryWords(trimmed, out value)
            || TryGeneral(trimmed, s_russian, out value)
            || TryGeneral(trimmed, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Общий разбор культуры — только если в тексте есть четырёхзначный год результата.
    /// </summary>
    /// <remarks>
    /// Общий разбор .NET читает числа датами: «1,5» — первое мая текущего года, «10.005» — 5-й год, «1 234,5» —
    /// 234-й. Такая подмена молчит, поэтому без года в тексте ответ — «не дата».
    /// </remarks>
    private static bool TryGeneral(string text, CultureInfo culture, out DateTime value)
    {
        if (DateTime.TryParse(text, culture, DateTimeStyles.None, out value)
            && value.Year >= 1000
            && text.Contains(value.Year.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            return true;

        value = default;
        return false;
    }

    /// <summary>Разбирает дату по явному формату .NET; <c>false</c> — текст формату не отвечает.</summary>
    public static bool TryParseExact(string? text, string format, out DateTime value) =>
        DateTime.TryParseExact(text?.Trim(), format, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    /// <summary>Дата словами: «15 марта 2026».</summary>
    private static bool TryWords(string text, out DateTime value)
    {
        value = default;

        string[] parts = text.Split([' ', ' '], StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 3) return false;

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int day)) return false;
        if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int year)) return false;

        int month = Month(parts[1]);

        if (month == 0 || day is < 1 or > 31) return false;

        try
        {
            value = new DateTime(year, month, day);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            // «31 июня» — в документе опечатка, а не дата; молча подвинуть её на первое июля значило бы выдать
            // выдуманный срок за прочитанный.
            return false;
        }
    }

    /// <summary>Номер месяца по слову; 0 — слово не месяц.</summary>
    private static int Month(string word)
    {
        foreach ((string start, int month) in s_months)
        {
            if (word.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return month;
        }

        return 0;
    }
}
