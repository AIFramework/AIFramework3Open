using System.Text.RegularExpressions;
using Xunit;

namespace AI.Agents.Interop.Tests;

/// <summary>
/// Храповик форм обмена с моделью (волна 8, шаг Ш2, развилка Р-1): сколько живых форм у каждого понятия — роли,
/// сообщения, настроек запроса, кадра потока, ответа, расхода, результата инструмента. Канон — формы контрактов;
/// старые формы AI.LLM остаются проводом и адаптерами с <c>[Obsolete]</c>, который называет форму контракта.
/// </summary>
/// <remarks>
/// Форма жива, пока ее вход (объявление, которым ее берет потребитель) не помечен <c>[Obsolete]</c>. Порог только
/// опускается: живых стало больше — появилась форма или снята пометка; меньше — опустите порог здесь же. Исчезнуть
/// форма не может: удаление только в 5.0. Новая форма с именем понятия, которой нет в списке, роняет тест.
/// </remarks>
public sealed partial class ExchangeFormsRatchetTests
{
    /// <summary>Форма понятия: имя, файл и вход, по которому видно, жива ли она.</summary>
    public sealed record Form(string Name, string File, string Entry);

    /// <summary>Понятие, его порог живых форм и признак имени новой формы.</summary>
    public sealed record Concept(string Name, int Threshold, Form[] Forms, string? NewName = null, string[]? Scope = null)
    {
        public override string ToString() => Name;
    }

    private static readonly string[] AgentSources = ["src/AI.LLM", "src/AI.Agents.Contracts", "src/AI.Agents.Interop", "src/AI.Script"];

    /// <summary>Понятия и пороги. Числа «было» — разведка волны 8 (llm-nlp-duplicates.md, L1–L4, L19).</summary>
    public static readonly Concept[] Concepts =
    [
        // L1. Было 4: перечисление AI.LLM, строки сообщения AI.LLM, перечисление контрактов, AuthorRole Semantic Kernel.
        // Ш2: Roles — [Obsolete] (4 → 3). Строки LLMMessage — провод до 5.0; AuthorRole — Ш5 (SK).
        new("role", 3,
        [
            new("Roles", "src/AI.LLM/Core/Models/Common/Messages/Roles.cs", @"^public enum Roles\b"),
            new("LLMMessage.*Role", "src/AI.LLM/Core/Models/Common/Messages/LLMMessage.cs", @"^public class LLMMessage\b"),
            new("MessageRole", "src/AI.Agents.Contracts/Models/MessageRole.cs", @"^public enum MessageRole\b"),
            new("AuthorRole (Semantic Kernel)", "src/AI.LLM/Integration/SemanticKernel/Adapters/MessageAdapter.cs", @"^public static class MessageAdapter\b"),
        ]),

        // Сообщение. Было 3: AI.LLM, контракты, ChatMessageContent Semantic Kernel. LLMMessage — проводной DTO
        // ChatLLMApi: пометить его — решение владельца (585 обращений при храповике устаревшего 0).
        new("message", 3,
        [
            new("LLMMessage", "src/AI.LLM/Core/Models/Common/Messages/LLMMessage.cs", @"^public class LLMMessage\b"),
            new("ModelMessage", "src/AI.Agents.Contracts/Models/ModelMessage.cs", @"^public sealed record ModelMessage\b"),
            new("ChatMessageContent (Semantic Kernel)", "src/AI.LLM/Integration/SemanticKernel/Adapters/MessageAdapter.cs", @"^public static class MessageAdapter\b"),
        ]),

        // L2. Было 5. Вход SendDataLLM и GenerateSettings — способ их создать. Ш2: LLMOptions — [Obsolete] (5 → 4);
        // GenerateSettings и SendDataLLM — провод, GenerationParametrs — клиенты своего протокола (L14/L16).
        new("settings", 4,
        [
            new("SendDataLLM", "src/AI.LLM/Core/Models/Common/Requests/SendDataLLM.cs", @"^\s*public SendDataLLM\("),
            new("GenerateSettings", "src/AI.LLM/Core/Models/Common/Requests/GenerateSettings.cs", @"^\s*public GenerateSettings\(|^\s*public static GenerateSettings \w+\("),
            new("GenerationParametrs", "src/AI.LLM/Core/Models/Common/Generation/GenerationParametrs.cs", @"^public class GenerationParametrs\b"),
            new("LLMOptions", "src/AI.LLM/Services/LLM/LLMOptions.cs", @"^public class LLMOptions\b"),
            new("ModelAsk", "src/AI.Agents.Contracts/Models/ModelAsk.cs", @"^public sealed record ModelAsk\b"),
        ]),

        // L3. Было 3. Перевод кадра — ModelTranslation.ToChunks/ToStreamChunk; LLMStreamChunk — провод до 5.0.
        new("chunk", 3,
        [
            new("LLMStreamChunk", "src/AI.LLM/Core/Models/Common/Responses/LLMStreamChunk.cs", @"^public class LLMStreamChunk\b"),
            new("LlmChunk", "src/AI.Agents.Contracts/Models/LlmChunk.cs", @"^public abstract record LlmChunk\b"),
            new("ReActTextChunk", "src/AI.LLM/Agents/ReAct/ReActTextChunk.cs", @"^public readonly record struct ReActTextChunk\b"),
        ], NewName: @"Chunk$", Scope: AgentSources),

        // Ответ. Было 2.
        new("answer", 2,
        [
            new("ChatCompletionsResponse", "src/AI.LLM/Core/Models/Common/Responses/ChatCompletionsResponse.cs", @"^public class ChatCompletionsResponse\b"),
            new("LlmAnswer", "src/AI.Agents.Contracts/Models/LlmAnswer.cs", @"^public sealed record LlmAnswer\b"),
        ]),

        // L4. Было 11. Ш2: UsageCost — [Obsolete] (11 → 10); Usage — провод, перевод один (ModelTranslation.ToUsage).
        new("usage", 10,
        [
            new("Usage", "src/AI.LLM/Core/Models/Common/Responses/Usage.cs", @"^public class Usage\b"),
            new("UsageCost", "src/AI.LLM/Core/Models/Common/Responses/UsageCost.cs", @"^public class UsageCost\b"),
            new("AgentUsage", "src/AI.LLM/Agents/AgentUsage.cs", @"^public sealed class AgentUsage\b"),
            new("ToolUsageEntry", "src/AI.LLM/Agents/AgentUsage.cs", @"^public sealed class ToolUsageEntry\b"),
            new("ModelUsage", "src/AI.Agents.Contracts/Models/ModelUsage.cs", @"^public sealed record ModelUsage\b"),
            new("CellStats", "src/AI.Agents.Contracts/Models/Routing/IModelOrderPolicy.cs", @"^public sealed record CellStats\b"),
            new("UsageInfo (Infinity)", "src/AI.LLM/Core/Models/Providers/Infinity/UsageInfo.cs", @"^public class UsageInfo\b"),
            new("OpenRouterRerankUsage", "src/AI.LLM/Core/Models/Providers/OpenRouter/OpenRouterRerankResponse.cs", @"^public class OpenRouterRerankUsage\b"),
            new("ExternalUsage (AI.Script)", "src/AI.Script/Runtime/ExternalUsage.cs", @"^public readonly record struct ExternalUsage\b"),
            new("LimitedRunBudget.Tokens", "src/AI.Agents.Interop/Engines/LimitedRunBudget.cs", @"^\s*public long Tokens\b"),
            new("RunStats.External* (AI.Script)", "src/AI.Script/Hosting/RunResult.cs", @"^\s*public long ExternalTokens\b"),
        ], NewName: @"Usage", Scope: AgentSources),

        // L19. Было 4.
        new("tool-result", 4,
        [
            new("ToolResult (AI.LLM, мультимодальный цикл)", "src/AI.LLM/Agents/Multimodal/ToolResult.cs", @"^public sealed class ToolResult\b"),
            new("ToolExecutionResult", "src/AI.LLM/Agents/Tools/ToolExecutionResult.cs", @"^public sealed class ToolExecutionResult\b"),
            new("ReActToolOutcome", "src/AI.LLM/Agents/ReAct/Tools/ReActToolOutcome.cs", @"^public sealed class ReActToolOutcome\b"),
            new("ToolResult (контракты)", "src/AI.Agents.Contracts/Tools/ToolResult.cs", @"^public sealed record ToolResult\b"),
        ], NewName: @"ToolResult$|ToolOutcome$|ToolExecutionResult$", Scope: AgentSources),
    ];

    /// <summary>Типы с именем понятия, которые его формой не являются: имя — почему.</summary>
    private static readonly Dictionary<string, string> NotForms = new(StringComparer.Ordinal)
    {
        ["AnswerChunk"] = "событие цикла ReAct (вид ReActEvent), а не кадр потока модели",
        ["ReasoningChunk"] = "событие цикла ReAct (вид ReActEvent), а не кадр потока модели",
        ["UsageRequest"] = "флаг тела запроса «прислать расход», а не расход",
    };

    /// <summary>
    /// Переводы расхода провайдера в расход контракта (<c>new ModelUsage</c> вне контрактов). Было 2:
    /// <c>ModelTranslation.ToUsage</c> и <c>PlanningEngineAdapter.Spend</c>; стал 1.
    /// </summary>
    private const int UsageTranslationsThreshold = 1;

    public static TheoryData<Concept> All()
    {
        var data = new TheoryData<Concept>();
        foreach (Concept concept in Concepts)
            data.Add(concept);
        return data;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void LiveForms_AreAtMostThreshold_AndThresholdIsLowered(Concept concept)
    {
        var problems = new List<string>();
        var live = new List<string>();
        foreach (Form form in concept.Forms)
        {
            bool? alive = IsLive(form);
            if (alive == null)
                problems.Add($"{form.Name}: вход «{form.Entry}» не найден в {form.File} — форма удаляется только в 5.0");
            else if (alive == true)
                live.Add(form.Name);
        }

        if (live.Count > concept.Threshold)
            problems.Add($"живых форм {live.Count} больше порога {concept.Threshold}: {string.Join(", ", live)}");
        if (live.Count < concept.Threshold)
            problems.Add($"живых форм {live.Count} меньше порога {concept.Threshold}: опустите порог ({string.Join(", ", live)})");

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Theory]
    [MemberData(nameof(All))]
    public void NewFormWithConceptName_IsListed(Concept concept)
    {
        if (concept.NewName == null)
            return;

        var known = concept.Forms.Select(form => form.Name.Split(' ')[0]).ToHashSet(StringComparer.Ordinal);
        var regex = new Regex(concept.NewName);
        var unknown = new List<string>();
        foreach (string file in Sources(concept.Scope!))
        {
            foreach (Match match in TypeDeclaration().Matches(File.ReadAllText(file)))
            {
                string name = match.Groups["name"].Value;
                if (regex.IsMatch(name) && !known.Contains(name) && !NotForms.ContainsKey(name))
                    unknown.Add($"{name} в {Repository.Relative(file)}");
            }
        }

        Assert.True(unknown.Count == 0,
            $"новая форма понятия «{concept.Name}»: {string.Join(", ", unknown)} — добавьте строку в Concepts или в NotForms с причиной");
    }

    [Fact]
    public void UsageTranslations_AreAtMostThreshold()
    {
        string contracts = Path.Combine(Repository.Root, "src", "AI.Agents.Contracts");
        string[] files = Sources(["src"])
            .Where(file => !file.StartsWith(contracts, StringComparison.OrdinalIgnoreCase))
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"new ModelUsage\b"))
            .Select(Repository.Relative)
            .ToArray();

        Assert.True(files.Length <= UsageTranslationsThreshold, $"переводов расхода {files.Length}: {string.Join(", ", files)}");
        Assert.True(files.Length >= UsageTranslationsThreshold,
            $"переводов расхода {files.Length} меньше порога {UsageTranslationsThreshold}: опустите порог ({string.Join(", ", files)})");
    }

    /// <summary>
    /// Жив ли вход формы: <see langword="null"/> — входа нет; <see langword="false"/> — над хотя бы одним найденным
    /// объявлением стоит <c>[Obsolete</c> и ни одно не живо.
    /// </summary>
    private static bool? IsLive(Form form)
    {
        string path = Path.Combine(Repository.Root, form.File);
        if (!File.Exists(path))
            return null;

        string[] lines = File.ReadAllLines(path);
        var entry = new Regex(form.Entry);
        bool found = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (!entry.IsMatch(lines[i]))
                continue;
            found = true;
            if (!Preamble(lines, i).Any(line => line.Contains("[Obsolete", StringComparison.Ordinal)))
                return true;
        }

        return found ? false : null;
    }

    /// <summary>Строки над объявлением до конца предыдущего члена: атрибуты и документация.</summary>
    private static IEnumerable<string> Preamble(string[] lines, int index)
    {
        for (int i = index - 1; i >= 0; i--)
        {
            string line = lines[i].Trim();
            if (line.EndsWith(';') || line.EndsWith('{') || line.EndsWith('}'))
                yield break;
            yield return line;
        }
    }

    private static IEnumerable<string> Sources(string[] roots)
    {
        foreach (string root in roots)
        {
            string directory = Path.Combine(Repository.Root, root);
            foreach (string file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            {
                string relative = Repository.Relative(file);
                if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal))
                    continue;
                yield return file;
            }
        }
    }

    [GeneratedRegex(@"\bpublic\s+(?:(?:sealed|static|abstract|readonly|partial)\s+)*(?:class|record|struct|enum|interface)(?:\s+struct|\s+class)?\s+(?<name>\w+)")]
    private static partial Regex TypeDeclaration();
}
