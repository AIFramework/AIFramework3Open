using AI.LLM.Agents.Planning;

namespace AI.LLM.Agents.Orchestration;

/// <summary>
/// Приемка шага с вердиктом: не только «принят или нет», но и исход с причиной (<see cref="StepVerdict"/>).
/// </summary>
/// <remarks>
/// Отдельный интерфейс рядом с <see cref="IAsyncStepValidator"/>, чтобы не ломать существующие реализации:
/// оркестратор берет вердикт, если приемка его дает, и тогда причина отказа доходит до итога шага.
/// </remarks>
public interface IStepJudge
{
    /// <summary>Вердикт по шагу.</summary>
    /// <param name="step">Шаг плана; его <see cref="PlanStep.DoneWhen"/> — критерий приемки.</param>
    /// <param name="result">Результат работы агента по шагу.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    Task<StepVerdict> JudgeAsync(PlanStep step, AgentResult result, CancellationToken cancellationToken = default);
}
