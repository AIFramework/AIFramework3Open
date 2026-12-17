using System.Reflection;
using AI.Agents.Contracts.Models;
using AI.Agents.Interop.Models;
using AI.LLM.Agents;
using AI.LLM.Core.Models.Common.Responses;
using Xunit;

namespace AI.Agents.Interop.Tests.Models;

/// <summary>
/// Один перевод расхода в расход контракта (Ш2, инвариант «ровно один перевод»): расход агента, собранный из одного
/// ответа, переводится в то же, что и сам ответ. Прежде у движка plan был свой перевод рядом с
/// <see cref="ModelTranslation.ToUsage(Usage)"/>.
/// </summary>
public sealed class UsageTranslationTests
{
    public static TheoryData<Usage> Answers() => new()
    {
        new Usage(),
        new Usage { PromptTokens = 10, CompletionTokens = 5 },
        new Usage { PromptTokens = 10, CompletionTokens = 5, CachedTokens = 4, ReasoningTokens = 3 },
        new Usage { Cost = 0.5m },
        new Usage { PromptTokens = 1, Cost = 0.25m },
        new Usage { PromptTokens = 7, CompletionTokens = 0, CachedTokens = 0, ReasoningTokens = 2 },
    };

    [Theory]
    [MemberData(nameof(Answers))]
    public void AgentUsageOfOneAnswer_TranslatesLikeTheAnswer(Usage answer)
    {
        var agent = new AgentUsage();
        typeof(AgentUsage).GetMethod("AddLlmUsage", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(agent, [answer, true]);

        ModelUsage? expected = answer.ToUsage();

        Assert.Equal(expected, agent.ToUsage());
    }

    [Fact]
    public void NoAgentUsage_IsNoUsage()
    {
        Assert.Null(((AgentUsage?)null).ToUsage());
        Assert.Null(new AgentUsage().ToUsage());
    }
}
