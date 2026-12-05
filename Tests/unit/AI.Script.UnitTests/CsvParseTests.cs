using AI.Script.Runtime;
using AI.Script.Std;
using Xunit;

namespace AI.Script.UnitTests;

/// <summary>
/// CSV (волна 7, решение Р13): один автомат разбора (CsvStream, им же читает Csv.Parse) и одна точка разбора
/// чисел — машинная запись, иначе DecimalText с локалью ru.
/// </summary>
public sealed class CsvParseTests
{
    private static ScriptTable Parse(string text) => Csv.Parse(text, string.Empty, header: true, source: "test.csv");

    [Fact]
    public void RussianExport_DecimalCommaIsNumber_DateStaysText()
    {
        ScriptTable t = Parse("дата;выручка;доля\n01.02.2024;1 234,5;12 %\n02.02.2024;99,25;7 %\n");

        Assert.Equal(ScriptType.Str, t[0].Type);
        Assert.Equal("01.02.2024", t[0][0].AsString());
        Assert.Equal(ScriptType.Num, t[1].Type);
        Assert.Equal(1234.5, t[1][0].AsNumber());
        Assert.Equal(99.25, t[1][1].AsNumber());
        Assert.Equal(0.12, t[2][0].AsNumber(), 12);
    }

    [Fact]
    public void MachineNumbers_KeepTheirMeaning()
    {
        ScriptTable t = Parse("x,y\n1.234,-2e-3\n5,7\n");

        Assert.Equal(1.234, t[0][0].AsNumber());
        Assert.Equal(-0.002, t[1][0].AsNumber());
    }

    [Fact]
    public void QuotedFieldsAndLineBreaks_SameAsStream()
    {
        ScriptTable t = Parse("имя,текст\n\"А\",\"строка 1\nстрока 2, с \"\"кавычками\"\"\"\r\nБ,просто\n");

        Assert.Equal(2, t.RowCount);
        Assert.Equal("строка 1\nстрока 2, с \"кавычками\"", t[1][0].AsString());
        Assert.Equal("просто", t[1][1].AsString());
    }

    [Fact]
    public void UnclosedQuote_IsAnError() =>
        Assert.Throws<ScriptError>(() => Parse("a,b\n\"x,1\n"));

    /// <summary>Дата с точками — не число и в DecimalText (общая точка разбора table.clean, dec.parse).</summary>
    [Theory]
    [InlineData("01.02.2024")]
    [InlineData("1,2,3")]
    public void DecimalText_RejectsRepeatedFractionSeparator(string text) =>
        Assert.False(DecimalText.TryParse(text, "ru", out _, out _));
}
