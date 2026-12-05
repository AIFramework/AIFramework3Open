using AI.NLP;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Нормализация и разбивка на слова (решение Д16, ошибки Т1 и Т2). Один путь — TextStandard.Normalize и
/// OnlyCharsAndDigit — у BM25, TFIDF, ProbDictHash и WordTokenizer.
/// </summary>
public sealed class TextNormalizationTests
{
    private const string Blob = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    /// <summary>Т1: слово «base64» больше не отключает нормализацию всего текста; строки не склеиваются.</summary>
    [Fact]
    public void Normalize_WordBase64_DoesNotDisableNormalization() =>
        Assert.Equal("формат base64 и формат данных", TextStandard.Normalize("Формат base64 и формат\nданных"));

    /// <summary>Настоящий кусок base64 (по содержимому) остаётся как есть, текст вокруг нормализуется.</summary>
    [Fact]
    public void Normalize_KeepsRealBase64Chunk()
    {
        string normalized = TextStandard.Normalize("Картинка:\n" + Blob + "\nКонец");

        Assert.Equal("картинка: " + Blob + " конец", normalized);
    }

    /// <summary>Т2: знак между словами — граница слова, а не склейка.</summary>
    [Theory]
    [InlineData("ключ/значение", "ключ значение")]
    [InlineData("3.14", "3 14")]
    [InlineData("формат\nданных", "формат данных")]
    [InlineData("Цена: 5 000 руб.", "цена 5 000 руб")]
    public void OnlyCharsAndDigit_SplitsOnSigns(string input, string expected) =>
        Assert.Equal(expected, TextStandard.OnlyCharsAndDigit(input));

    /// <summary>Кусок base64 — не слово: в разбивке на слова его нет.</summary>
    [Fact]
    public void OnlyCharsAndDigit_DropsBase64() =>
        Assert.Equal("до после", TextStandard.OnlyCharsAndDigit("до " + Blob + " после"));

    /// <summary>Т1 на пути поиска: документ со словом «base64» находится по слову со стыка строк.</summary>
    [Fact]
    public void Bm25_FindsWordAcrossLineBreak()
    {
        var index = new BM25(["Описание: формат base64 для\nданных", "Совсем другой текст про погоду"]);

        Assert.True(index.Score("данных", 0) > 0);
        Assert.Equal(0, index.Search("данных"));
    }
}
