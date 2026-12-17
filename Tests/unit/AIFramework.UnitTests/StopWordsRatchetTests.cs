using System.Text.RegularExpressions;
using AIFramework.UnitTests.Dsp;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Храповик стоп-слов (волна 8): список стоп-слов один на язык. Список узнается по содержанию, а не по имени: файл
/// кода в <c>src</c> или <c>Tools</c>, где упомянуто слово «stop» и строками перечислены три частых служебных слова
/// языка. Порог равен числу на 17.12.2026: русский — <c>RussianStopWords</c>, английский — Atlas.
/// </summary>
public sealed partial class StopWordsRatchetTests
{
    /// <summary>Служебные слова-признаки языка: все три строками в одном файле — там перечислен список.</summary>
    private static readonly Dictionary<string, string[]> Markers = new(StringComparer.Ordinal)
    {
        ["ru"] = ["\"и\"", "\"в\"", "\"на\""],
        ["en"] = ["\"the\"", "\"of\"", "\"and\""],
    };

    /// <summary>Где живет список каждого языка. Второй список того же языка роняет тест.</summary>
    private static readonly Dictionary<string, string[]> Homes = new(StringComparer.Ordinal)
    {
        ["ru"] = ["src/AI.NLP/RussianStopWords.cs"],
        ["en"] = ["Tools/Atlas/CodeTokenizer.cs"],
    };

    [Theory]
    [InlineData("ru")]
    [InlineData("en")]
    public void OneStopListPerLanguage(string language)
    {
        string root = DspGolden.RepositoryRoot;
        string[] found = [.. new[] { "src", "Tools" }
            .SelectMany(dir => Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories))
            .Select(file => (Path: Path.GetRelativePath(root, file).Replace('\\', '/'), File: file))
            .Where(f => !f.Path.Split('/').Any(part => part is "bin" or "obj" or "bin-light" or "obj-light"))
            .Where(f => IsStopList(File.ReadAllText(f.File), Markers[language]))
            .Select(f => f.Path)
            .Order(StringComparer.Ordinal)];

        Assert.Equal(Homes[language], found);
    }

    private static bool IsStopList(string code, string[] markers) =>
        Stop().IsMatch(code) && markers.All(code.Contains);

    [GeneratedRegex("stop", RegexOptions.IgnoreCase)]
    private static partial Regex Stop();
}
