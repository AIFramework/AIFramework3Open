using System.Text.Json;
using AI.Agents.Contracts.Models;
using Xunit;

namespace AI.Agents.Contracts.Tests;

/// <summary>Извлекатель JSON: обертки ответа модели вокруг одного верного значения (схема В из набора SchemaCases).</summary>
public sealed class JsonCandidatesTests
{
    private const string Answer = """{"topic":"космос","style":"тихий } и { скобки"}""";

    public static TheoryData<string> Wrappings() => new()
    {
        Answer,
        "```json\n" + Answer + "\n```",
        "```\n" + Answer + "\n```",
        "<think>Сначала тема: {не json}. Потом стиль.</think>" + Answer,
        "<think>план</think>\n```json\n" + Answer + "\n```",
        "Вот ответ:\n" + Answer + "\nНадеюсь, подойдет.",
        "Сначала черновик {не json}, итог: " + Answer + " — готово.",
    };

    [Theory]
    [MemberData(nameof(Wrappings))]
    public void Extract_FindsTheValue_InEveryWrapping(string text)
    {
        IReadOnlyList<JsonElement> found = JsonCandidates.Extract(text);

        Assert.Contains(found, c => c.ValueKind == JsonValueKind.Object && c.GetProperty("style").GetString() == "тихий } и { скобки");
    }

    [Fact]
    public void StripWrapping_RemovesThinkAndFence()
    {
        Assert.Equal(Answer, JsonCandidates.StripWrapping("<think>x</think>\n```json\n" + Answer + "\n```"));
        Assert.Equal("", JsonCandidates.StripWrapping(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Не могу ответить.")]
    [InlineData("""{"topic":"обрыв","style":""")]
    public void Extract_NoJson_NoCandidates_NothingRepaired(string? text)
    {
        Assert.Empty(JsonCandidates.Extract(text));
    }

    [Fact]
    public void Extract_KeepsOrder_WholeTextFirst_NoDuplicates()
    {
        IReadOnlyList<JsonElement> found = JsonCandidates.Extract("""[{"a":1},{"a":2}]""");

        Assert.Equal(JsonValueKind.Array, found[0].ValueKind);
        Assert.Equal(found.Count, found.Select(f => f.GetRawText()).Distinct().Count());
    }
}
