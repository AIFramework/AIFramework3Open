using AI.LLM.Agents.Planning;
using AI.LLM.Core.Abstractions;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Core.Models.Common.Requests;
using Serilog;

namespace AI.LLM.Agents.Orchestration;

/// <summary>
/// Приёмка шага по его критерию готовности (<see cref="PlanStep.DoneWhen"/>): модель отвечает,
/// удовлетворяет ли результат критерию.
/// </summary>
/// <remarks>
/// Планировщик требует <c>done_when</c> для каждого шага и объясняет модели, каким он должен
/// быть, — но проверить естественно-языковой критерий может только другая модель. Без такой
/// приёмки «выполнено» означает лишь то, что исполнитель отработал, и план шёл дальше с планом
/// работы вместо самой работы.
/// <para>
/// Шаг принят только при явном положительном вердикте (<see cref="StepVerdict"/>): пустой, неразобранный и
/// отрицательный вердикт — «не принято» с исходом и причиной. Сбой обращения к модели — не вердикт: он уходит
/// наверх исключением.
/// </para>
/// </remarks>
public sealed class LlmStepValidator : IAsyncStepValidator, IStepJudge
{
    private readonly ILLMClient _llm;
    private readonly GenerateSettings _settings;
    private readonly int _maxAnswerChars;
    private readonly bool _structured;

    /// <param name="llm">Клиент модели, выполняющей приёмку.</param>
    /// <param name="settings">
    /// Настройки генерации. <c>null</c> — температура 0 и короткий ответ: приёмке нужно решение,
    /// а не рассуждение.
    /// </param>
    /// <param name="maxAnswerChars">
    /// До скольких символов урезать проверяемый ответ. Критерий готовности почти всегда виден по
    /// началу результата, а полный текст шага может быть очень длинным.
    /// </param>
    public LlmStepValidator(ILLMClient llm, GenerateSettings settings = null, int maxAnswerChars = 4000)
        : this(llm, settings, maxAnswerChars, structuredVerdict: false)
    {
    }

    /// <param name="llm">Клиент модели, выполняющей приёмку.</param>
    /// <param name="settings">Настройки генерации; <c>null</c> — температура 0 и короткий ответ.</param>
    /// <param name="maxAnswerChars">До скольких символов урезать проверяемый ответ.</param>
    /// <param name="structuredVerdict">
    /// Просить вердикт по схеме (<see cref="StepVerdict.Schema"/>, <c>response_format</c>): модель, которая умеет
    /// структурированный вывод, отвечает объектом, и текст не разбирается. <c>false</c> — одно слово текстом,
    /// разбор текста — объявленный запасной путь (<see cref="StepVerdict.FromText"/>, предупреждение в журнал).
    /// </param>
    public LlmStepValidator(ILLMClient llm, GenerateSettings settings, int maxAnswerChars, bool structuredVerdict)
    {
        _llm = llm ?? throw new ArgumentNullException(nameof(llm));
        _settings = settings;
        _maxAnswerChars = Math.Max(200, maxAnswerChars);
        _structured = structuredVerdict;
    }

    /// <inheritdoc/>
    public async Task<bool> IsSuccessAsync(
        PlanStep step, AgentResult result, CancellationToken cancellationToken = default) =>
        (await JudgeAsync(step, result, cancellationToken).ConfigureAwait(false)).IsAccepted;

    /// <inheritdoc/>
    public async Task<StepVerdict> JudgeAsync(
        PlanStep step, AgentResult result, CancellationToken cancellationToken = default)
    {
        var answer = result?.Answer?.Trim();
        if (string.IsNullOrEmpty(answer))
            return new StepVerdict(StepVerdictKind.Rejected, "ответ шага пуст");

        // Критерий шага, а при его отсутствии — само задание шага.
        var criterion = !string.IsNullOrWhiteSpace(step?.DoneWhen)
            ? step.DoneWhen.Trim()
            : step?.Description?.Trim();

        // Проверять нечем: выдумывать критерий приёмка не вправе, а молчание проверки — не «принято».
        if (string.IsNullOrWhiteSpace(criterion))
            return new StepVerdict(StepVerdictKind.NotChecked, "у шага нет ни критерия готовности, ни описания");

        if (answer.Length > _maxAnswerChars)
            answer = answer[.._maxAnswerChars] + "…";

        try
        {
            var text = await _llm
                .SendAsync(BuildMessages(criterion, answer, _structured), Settings(), cancellationToken)
                .ConfigureAwait(false);

            StepVerdict verdict = StepVerdict.Parse(text);
            if (verdict.FromText && _structured)
                Log.Warning("LlmStepValidator: шаг {StepId} — ответ не по схеме, вердикт разобран из текста (запасной путь): {Kind}",
                    step?.Id, verdict.Kind);
            else if (verdict.FromText)
                Log.Information("LlmStepValidator: шаг {StepId} — вердикт текстом (запасной путь без схемы): {Kind}", step?.Id, verdict.Kind);

            if (!verdict.IsAccepted)
                Log.Warning("LlmStepValidator: шаг {StepId} не принят ({Kind}): {Reason}", step?.Id, verdict.Kind, verdict.Reason);

            return verdict;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Сбой хоста модели — не вердикт: ни «принят», ни «отклонён». Шаг без приёмки не выдаётся за
            // принятый; причина уходит наверх, и итог прогона называет её кодом сбоя модели.
            Log.Warning(ex, "LlmStepValidator: приёмка шага {StepId} не отработала: сбой модели", step?.Id);
            throw AI.LLM.Clients.Base.LlmRequestException.FromClient(ex);
        }
    }

    private GenerateSettings Settings()
    {
        var settings = _settings?.Clone() ?? GenerateSettings.With(temperature: 0.0, maxTokens: _structured ? 200 : 16, topP: 0.95, topK: 20, minTokens: 8, repetitionPenalty: 1.05);
        if (_structured)
            settings.ResponseFormat = ResponseFormat.CreateJsonSchema("step_verdict", StepVerdict.Schema);
        return settings;
    }

    private static List<LLMMessage> BuildMessages(string criterion, string answer, bool structured) =>
    [
        LLMMessage.CreateMessage(
            Roles.System,
            "Ты — приёмка результата. Тебе дают КРИТЕРИЙ ГОТОВНОСТИ и РЕЗУЛЬТАТ работы.\n"
            + (structured
                ? "Ответь объектом JSON: verdict — \"yes\", если результат удовлетворяет критерию, \"no\" — если нет; "
                  + "reason — одна фраза почему.\n"
                : "Ответь одним словом: ДА — если результат удовлетворяет критерию, НЕТ — если нет.\n")
            + "План работы, обещание сделать позже, отчёт об отказе и пересказ задания критерию "
            + "НЕ удовлетворяют."
            + (structured ? "" : " Ничего, кроме одного слова, не пиши.")),

        LLMMessage.CreateMessage(
            Roles.User,
            $"КРИТЕРИЙ ГОТОВНОСТИ:\n{criterion}\n\nРЕЗУЛЬТАТ:\n{answer}"),
    ];
}
