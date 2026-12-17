using AI.DataStructs.Algebraic;
using AI.ExplainitALL.Metrics;
using AI.LLM.Agents.Guards;
using Xunit;

namespace AI.LLM.UnitTests;

/// <summary>
/// E30 (волна 8), класс случаев: проверка, которая не состоялась, не выдается за пройденную. Прежде исключение
/// в проверке давало <c>Pass(0.5)</c>, а пустой запрос или ответ — <c>Pass()</c>.
/// </summary>
public sealed class HallucinationGuardTests
{
    private sealed class ThrowingMatrix : ISimMatrix
    {
        public Matrix GenerateMatrix(IEnumerable<string> ans, IEnumerable<string> support) =>
            throw new InvalidOperationException("модель сходства недоступна");
    }

    private static HallucinationGuard Guard() => new(new CheckingForHallucinations(new ThrowingMatrix()));

    public static TheoryData<string, string, string> NotChecked() => new()
    {
        { "Какая столица Франции?", "Париж.", "модель сходства недоступна" },
        { "Какая столица Франции?", "", "пустой ответ" },
        { "Какая столица Франции?", "   ", "пустой ответ" },
        { "", "Париж.", "пустой запрос" },
    };

    [Theory]
    [MemberData(nameof(NotChecked))]
    public async Task CheckNotDone_IsFailWithReason(string query, string answer, string reason)
    {
        GuardResult result = await Guard().CheckAsync(query, answer);

        Assert.False(result.Passed);
        Assert.Contains(reason, result.Reason, StringComparison.Ordinal);
        Assert.Equal(0.0, result.Score);
    }

    [Fact]
    public async Task Cancellation_IsNotAVerdict()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Guard().CheckAsync("q", "a", cancelled.Token));
    }
}
