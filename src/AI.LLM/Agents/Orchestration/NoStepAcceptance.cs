using AI.LLM.Agents.Planning;

namespace AI.LLM.Agents.Orchestration;

/// <summary>
/// Приемка выключена: каждый шаг идет дальше с исходом <see cref="StepVerdictKind.Skipped"/> — «не проверялся», а не
/// «принят». Так приемка остается параметром: ее нет, пока ее не выбрали.
/// </summary>
public sealed class NoStepAcceptance : IStepValidator, IAsyncStepValidator, IStepJudge
{
    private static readonly StepVerdict Verdict = new(StepVerdictKind.Skipped, "приемка шага выключена");

    private NoStepAcceptance()
    {
    }

    /// <summary>Единственный экземпляр.</summary>
    public static NoStepAcceptance Instance { get; } = new();

    /// <summary>Шаг идет дальше без проверки.</summary>
    /// <param name="step">Шаг плана.</param>
    /// <param name="result">Результат шага.</param>
    /// <returns>Всегда <see langword="true"/>: проверки нет.</returns>
    public bool IsSuccess(PlanStep step, AgentResult result) => true;

    /// <summary>Шаг идет дальше без проверки.</summary>
    /// <param name="step">Шаг плана.</param>
    /// <param name="result">Результат шага.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Всегда <see langword="true"/>: проверки нет.</returns>
    public Task<bool> IsSuccessAsync(PlanStep step, AgentResult result, CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    /// <inheritdoc/>
    public Task<StepVerdict> JudgeAsync(PlanStep step, AgentResult result, CancellationToken cancellationToken = default) =>
        Task.FromResult(Verdict);
}
