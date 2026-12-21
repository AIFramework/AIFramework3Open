using System.Text.Json;
using AI.Agents.Contracts.Models;
using Xunit;

namespace AI.Agents.Contracts.Tests;

/// <summary>
/// Проверка ответа по схеме: сверка с Python jsonschema 4.26 на общем наборе (SchemaCases), загрузка схемы с отказом на
/// незнакомом слове, предел глубины как параметр.
/// </summary>
public sealed class ResponseSchemaTests
{
    private static readonly string Cases = Path.Combine(Repository.Root, "Tests/unit/AI.Agents.Contracts.Tests/SchemaCases");

    public static TheoryData<string> CaseNames()
    {
        var data = new TheoryData<string>();
        foreach (JsonElement c in Read("cases.json").GetProperty("cases").EnumerateArray())
            data.Add(c.GetProperty("name").GetString()!);
        return data;
    }

    /// <summary>
    /// Вердикт тот же, что у jsonschema; названные в случае нарушения находят обе проверки. Предел глубины есть только
    /// у <see cref="ResponseSchema"/>: там jsonschema говорит «верно», а проверка — <c>depth</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Check_AgreesWithJsonSchema(string name)
    {
        JsonElement @case = Read("cases.json").GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
        JsonElement verdict = Read("jsonschema.json").GetProperty("verdicts").GetProperty(name);
        int maxDepth = @case.TryGetProperty("maxDepth", out JsonElement depth) ? depth.GetInt32() : ResponseSchema.DefaultMaxDepth;
        bool depthOnly = @case.TryGetProperty("depthOnly", out JsonElement only) && only.GetBoolean();
        ResponseSchema schema = ResponseSchema.Load(Read("schemas.json").GetProperty(@case.GetProperty("schema").GetString()!), maxDepth: maxDepth);

        IReadOnlyList<SchemaIssue> issues = schema.Check(@case.GetProperty("value"));

        bool jsonSchemaValid = verdict.GetProperty("valid").GetBoolean();
        if (depthOnly)
        {
            Assert.True(jsonSchemaValid);
            Assert.NotEmpty(issues);
        }
        else
        {
            Assert.Equal(jsonSchemaValid, issues.Count == 0);
        }

        var theirs = verdict.GetProperty("issues").EnumerateArray()
            .Select(i => (i.GetProperty("path").GetString()!, i.GetProperty("keyword").GetString()!)).ToHashSet();
        var ours = issues.Select(i => (i.Path, i.Keyword)).ToHashSet();
        foreach (JsonElement expected in @case.TryGetProperty("expect", out JsonElement list) ? list.EnumerateArray() : Enumerable.Empty<JsonElement>())
        {
            (string, string) issue = (expected.GetProperty("path").GetString()!, expected.GetProperty("keyword").GetString()!);
            Assert.Contains(issue, ours);
            if (!depthOnly)
                Assert.Contains(issue, theirs);
        }
    }

    /// <summary>Набор и вердикты согласованы: у каждого случая есть вердикт jsonschema (иначе пересоберите check_jsonschema.py).</summary>
    [Fact]
    public void Verdicts_CoverEveryCase()
    {
        JsonElement verdicts = Read("jsonschema.json").GetProperty("verdicts");
        string[] names = [.. Read("cases.json").GetProperty("cases").EnumerateArray().Select(c => c.GetProperty("name").GetString()!)];

        Assert.Equal(names.Order(), verdicts.EnumerateObject().Select(v => v.Name).Order());
    }

    [Theory]
    [InlineData("""{"type":"string","pattern":"^a"}""", "pattern")]
    [InlineData("""{"type":"string","format":"date"}""", "format")]
    [InlineData("""{"allOf":[{"type":"string"}]}""", "allOf")]
    [InlineData("""{"not":{"type":"string"}}""", "not")]
    [InlineData("""{"if":{"type":"string"},"then":{"minLength":1}}""", "if")]
    [InlineData("""{"type":"object","patternProperties":{"^a":{}}}""", "patternProperties")]
    [InlineData("""{"type":"array","uniqueItems":true}""", "uniqueItems")]
    [InlineData("""{"type":"string","default":"x"}""", "default")]
    [InlineData("""{"type":["string","null"]}""", "type")]
    [InlineData("""{"$ref":"https://example.org/s.json"}""", "$ref")]
    [InlineData("""{"$ref":"#/$defs/none","$defs":{}}""", "$ref")]
    [InlineData("""{"type":"object","properties":{"a":{"$defs":{}}}}""", "$defs")]
    public void Load_UnknownOrWrongKeyword_IsLoadError_WithPathAndWord(string schema, string keyword)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => ResponseSchema.Load(Json(schema)));

        Assert.Contains($"«{keyword}»", error.Message, StringComparison.Ordinal);
        Assert.Contains("$", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_AllowsNotesAndRecursiveRefs()
    {
        ResponseSchema schema = ResponseSchema.Load(Json(
            """{"$schema":"https://json-schema.org/draft/2020-12/schema","title":"t","description":"d","$defs":{"n":{"type":"object","properties":{"next":{"anyOf":[{"$ref":"#/$defs/n"},{"type":"null"}]}}}},"$ref":"#/$defs/n"}"""),
            name: "node");

        Assert.Equal("node", schema.Name);
        Assert.Empty(schema.Check(Json("""{"next":{"next":null}}""")));
    }

    [Fact]
    public void Depth_IsData_AndIssueNamesThePath()
    {
        JsonElement schema = Json("""{"$defs":{"n":{"type":"object","properties":{"next":{"$ref":"#/$defs/n"}}}},"$ref":"#/$defs/n"}""");
        JsonElement value = Json("""{"next":{"next":{"next":{}}}}""");

        Assert.Empty(ResponseSchema.Load(schema, maxDepth: 3).Check(value));
        SchemaIssue issue = Assert.Single(ResponseSchema.Load(schema, maxDepth: 2).Check(value));
        Assert.Equal(("$.next.next.next", "depth"), (issue.Path, issue.Keyword));
        Assert.Contains("не глубже 2", issue.ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => ResponseSchema.Load(schema, maxDepth: 0));
    }

    [Fact]
    public void Issue_ReadsAsRemark()
    {
        IReadOnlyList<SchemaIssue> issues = ResponseSchema.Load(Json("""{"type":"object","properties":{"part":{"enum":["hero","faq"]}}}"""))
            .Check(Json("""{"part":"header"}"""));

        Assert.Equal("поле $.part: ожидалось одно из [hero, faq], пришло «header» (enum)", Assert.Single(issues).ToString());
    }

    private static JsonElement Read(string file) => Json(File.ReadAllText(Path.Combine(Cases, file)));

    private static JsonElement Json(string text)
    {
        using JsonDocument document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
