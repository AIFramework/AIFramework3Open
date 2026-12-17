using System.Reflection;
using System.Text.RegularExpressions;
using AI.Agents.Contracts.Models;
using AI.Agents.Interop.Models;
using AI.LLM.API.LLMAPI;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Core.Models.Common.Responses;
using Xunit;

namespace AI.Agents.Interop.Tests.Models;

/// <summary>
/// Р-1 (а), Ш2: формы обмена с моделью AI.LLM — провод и адаптеры. Их вход помечен <c>[Obsolete]</c>, и сообщение
/// называет форму контракта и метод перевода: переход в одну строку. Перевод живет в Interop (AI.LLM на AI.Agents.*
/// не ссылается).
/// </summary>
#pragma warning disable CS0618 // старые формы проверяются намеренно
public sealed partial class ObsoleteFormsTests
{
    private static readonly Assembly Llm = typeof(LLMMessage).Assembly;
    private static readonly Assembly Contracts = typeof(ModelAsk).Assembly;
    private static readonly Type[] Translators = [typeof(ModelTranslation), typeof(ModelPort)];

    /// <summary>Входы, которые Р-1 переводит в адаптеры: тип целиком или его конструкторы.</summary>
    public static TheoryData<string> Entries() => new()
    {
        "AI.LLM.Core.Models.Common.Messages.Roles",
        "AI.LLM.Services.LLM.LLMBase",
        "AI.LLM.Services.LLM.LLMOptions",
        "AI.LLM.Services.LLM.LLMWithOpenRouterClient",
        "AI.LLM.Services.LLM.LLMWithVLLMClient",
        "AI.LLM.Core.Models.Common.Responses.UsageCost",
    };

    [Theory]
    [MemberData(nameof(Entries))]
    public void Entry_IsObsolete_AndNamesContractFormAndTranslation(string entry)
    {
        bool constructors = entry.EndsWith("..ctor", StringComparison.Ordinal);
        Type type = Llm.GetType(constructors ? entry[..^6] : entry, throwOnError: true)!;
        MemberInfo[] members = constructors ? type.GetConstructors() : [type];

        Assert.NotEmpty(members);
        foreach (MemberInfo member in members)
        {
            ObsoleteAttribute? obsolete = member.GetCustomAttribute<ObsoleteAttribute>();
            Assert.True(obsolete != null, $"{entry}: нет [Obsolete]");
            Assert.False(obsolete.IsError, $"{entry}: [Obsolete] не должен ломать сборку");
            CheckWayOut(entry, obsolete.Message);
        }
    }

    /// <summary>Любая пометка форм AI.LLM с переходом на контракт называет существующие форму и перевод.</summary>
    [Fact]
    public void EveryContractWayOut_InLlm_PointsToExistingFormAndTranslation()
    {
        int checkedCount = 0;
        foreach (Type type in Llm.GetExportedTypes())
        {
            IEnumerable<MemberInfo> members =
                [type, .. type.GetConstructors(), .. type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)];
            foreach (MemberInfo member in members)
            {
                if (member.GetCustomAttribute<ObsoleteAttribute>()?.Message is { } message && message.Contains(FormMarker, StringComparison.Ordinal))
                {
                    CheckWayOut($"{type.FullName}.{member.Name}", message);
                    checkedCount++;
                }
            }
        }

        Assert.True(checkedCount >= 7, $"проверено пометок: {checkedCount}");
    }

    private const string FormMarker = "Форма контракта — ";

    private static void CheckWayOut(string entry, string? message)
    {
        Assert.False(string.IsNullOrWhiteSpace(message), $"{entry}: пустое сообщение");

        Match form = ContractForm().Match(message!);
        Assert.True(form.Success, $"{entry}: сообщение не называет форму контракта: {message}");
        string formName = form.Groups["name"].Value;
        Assert.True(Contracts.GetExportedTypes().Any(t => t.Name == formName), $"{entry}: формы контракта {formName} нет");

        Match translation = Translation().Match(message!);
        Assert.True(translation.Success, $"{entry}: сообщение не называет перевод: {message}");
        string owner = translation.Groups["type"].Value;
        string method = translation.Groups["method"].Value;
        Type? translator = Translators.FirstOrDefault(t => t.Name == owner);
        Assert.True(translator != null, $"{entry}: перевод в неизвестном типе {owner}");
        Assert.True(translator.GetMethods(BindingFlags.Public | BindingFlags.Static).Any(m => m.Name == method),
            $"{entry}: метода {owner}.{method} нет");

        Assert.Contains("5.0", message!, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"Форма контракта — (?<name>\w+)")]
    private static partial Regex ContractForm();

    [GeneratedRegex(@"(?<type>ModelTranslation|ModelPort)\.(?<method>\w+)")]
    private static partial Regex Translation();

    // --- новые переводы ---

    [Theory]
    [InlineData(Roles.System, MessageRole.System)]
    [InlineData(Roles.User, MessageRole.User)]
    [InlineData(Roles.Assistant, MessageRole.Assistant)]
    [InlineData(Roles.Tool, MessageRole.Tool)]
    public void Role_TranslatesToContractRole(Roles role, MessageRole expected)
    {
        Assert.Equal(expected, role.ToMessageRole());
    }

    [Fact]
    public void EveryRole_Translates()
    {
        foreach (Roles role in Enum.GetValues<Roles>())
            Assert.NotEqual(MessageRole.Unknown, role.ToMessageRole());

        Assert.Throws<ArgumentOutOfRangeException>(() => ((Roles)99).ToMessageRole());
    }

    public static TheoryData<string?, string?, string[]> StreamChunks() => new()
    {
        { null, null, [] },
        { "", "", [] },
        { "текст", null, ["Text:текст"] },
        { null, "думаю", ["Reasoning:думаю"] },
        { "текст", "думаю", ["Reasoning:думаю", "Text:текст"] },
    };

    /// <summary>Кадр провода в кадры контракта: размышление раньше текста, пустое не уходит.</summary>
    [Theory]
    [MemberData(nameof(StreamChunks))]
    public void StreamChunk_TranslatesToContractChunks(string? content, string? reasoning, string[] expected)
    {
        var chunk = new LLMStreamChunk { Content = content, Reasoning = reasoning };

        string[] frames = [.. chunk.ToChunks().Select(Describe)];

        Assert.Equal(expected, frames);
    }

    /// <summary>Кадр контракта обратно в кадр провода; итог кадром провода не бывает.</summary>
    [Fact]
    public void ContractChunk_TranslatesBack()
    {
        Assert.Equal("текст", new LlmChunk.Text { Chunk = "текст" }.ToStreamChunk()!.Content);
        Assert.Equal("думаю", new LlmChunk.Reasoning { Chunk = "думаю" }.ToStreamChunk()!.Reasoning);
        Assert.Null(new LlmChunk.Final { Answer = new LlmAnswer { Status = LlmStatus.Ok } }.ToStreamChunk());
    }

    private static string Describe(LlmChunk chunk) => chunk switch
    {
        LlmChunk.Text text => "Text:" + text.Chunk,
        LlmChunk.Reasoning reasoning => "Reasoning:" + reasoning.Chunk,
        _ => chunk.GetType().Name,
    };

    /// <summary>Тело тела запроса по-прежнему собирается: адаптер работает (Р-1 не меняет поведение).</summary>
    [Fact]
    public void SendData_StillBuilds()
    {
        var data = new SendDataLLM("модель");

        Assert.Equal("модель", data.ModelName);
    }
}
