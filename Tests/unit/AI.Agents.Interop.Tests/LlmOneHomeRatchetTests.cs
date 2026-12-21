using System.Text.RegularExpressions;
using Xunit;

namespace AI.Agents.Interop.Tests;

/// <summary>
/// Храповик разбора ответа модели (записка MAS 21.12, работа 2): сколько файлов несут свою копию механизма разбора
/// структурного ответа. Порог только опускается: число выросло — появилась еще одна копия, число упало — опустите порог.
/// </summary>
/// <remarks>
/// Считаются исходники слоя агентов и моделей: <c>src/AI.LLM/Agents</c>, <c>src/AI.Agents.Contracts</c>,
/// <c>src/AI.Agents.Interop</c>, <c>src/AI.Script.Llm</c>. Признак — текст, без которого копию не написать. Дом механизма
/// (<see cref="Mechanism.Home"/>) в счет не входит.
/// </remarks>
public sealed class LlmOneHomeRatchetTests
{
    private static readonly string[] Scope =
        ["src/AI.LLM/Agents", "src/AI.Agents.Contracts", "src/AI.Agents.Interop", "src/AI.Script.Llm"];

    /// <summary>Механизм, его признак и порог.</summary>
    public sealed record Mechanism(string Name, string Pattern, int Threshold, string? Home = null)
    {
        public override string ToString() => Name;
    }

    /// <summary>Механизмы и пороги.</summary>
    public static readonly Mechanism[] Mechanisms =
    [
        // Извлечение JSON из ответа модели: поиск скобок в тексте или строгий разбор текста ответа. Было 6:
        // ReActJsonParser, PlanGenerator.ExtractJsonBlock, Agent.PromptFallback, StepVerdict.FromJson, JsonIsland,
        // LlmAnswers.RequireJson. Дом — JsonCandidates (работа 2). Порт без матрицы перешел на дом; RequireJson остался
        // [Obsolete]-адаптером до 5.0, остальные четыре в AI.LLM и AI.Script.Llm (без ссылки на Contracts) — до Ш8 (В2 «в»).
        new("json-extractors", @"case '\{'|IndexOf\('\{'|is not \('\{'|JsonDocument\.Parse\(answer\.Text\)|return FromJson\(text\)", Threshold: 6,
            Home: "src/AI.Agents.Contracts/Models/JsonCandidates.cs"),

        // Снятие оград Markdown (```) с ответа модели. Было 3: Agent.PromptFallback, ReActJsonParser, ScriptPrompt.
        new("code-fences", "\"```", Threshold: 3, Home: "src/AI.Agents.Contracts/Models/JsonCandidates.cs"),

        // Проверка значения по JSON Schema: чтение ключевого слова схемы (генераторы схем его пишут, а не читают). Было 0,
        // дом — ResponseSchema.
        new("schema-validators", @"case ""additionalProperties""|TryGetProperty\(""additionalProperties""", Threshold: 0,
            Home: "src/AI.Agents.Contracts/Models/ResponseSchema.cs"),
    ];

    public static TheoryData<Mechanism> All()
    {
        var data = new TheoryData<Mechanism>();
        foreach (Mechanism mechanism in Mechanisms)
            data.Add(mechanism);
        return data;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Copies_DoNotGrow(Mechanism mechanism)
    {
        string[] found = Offenders(mechanism);

        Assert.True(found.Length <= mechanism.Threshold,
            $"{mechanism.Name}: {found.Length} мест при пороге {mechanism.Threshold} — появилась еще одна копия, " +
            "используйте общую реализацию: " + string.Join(", ", found));
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Threshold_FollowsTheCount(Mechanism mechanism)
    {
        string[] found = Offenders(mechanism);

        Assert.True(found.Length >= mechanism.Threshold,
            $"{mechanism.Name}: мест стало {found.Length}, порог {mechanism.Threshold} — опустите порог до {found.Length} " +
            "в LlmOneHomeRatchetTests, чтобы копия не вернулась незаметно.");
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Home_HoldsTheMechanism(Mechanism mechanism)
    {
        if (mechanism.Home == null)
            return;

        string path = Path.Combine(Repository.Root, mechanism.Home);
        Assert.True(File.Exists(path), $"{mechanism.Name}: дома механизма {mechanism.Home} нет.");

        // Иначе счет выше проверял бы пустоту: признак должен находить и саму общую реализацию.
        Assert.Matches(new Regex(mechanism.Pattern, RegexOptions.CultureInvariant), File.ReadAllText(path));
    }

    private static string[] Offenders(Mechanism mechanism)
    {
        var pattern = new Regex(mechanism.Pattern, RegexOptions.CultureInvariant);

        return [.. Scope
            .Select(dir => Path.Combine(Repository.Root, dir))
            .Where(Directory.Exists)
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            .Select(Repository.Relative)
            .Where(path => !IsExcluded(path) && path != mechanism.Home)
            .Where(path => pattern.IsMatch(File.ReadAllText(Path.Combine(Repository.Root, path))))
            .Distinct()
            .OrderBy(path => path, StringComparer.Ordinal)];
    }

    private static bool IsExcluded(string path) =>
        path.Split('/').Any(part => part is "bin" or "obj" or "bin-light" or "obj-light");
}
