using AI.LLM.Agents;
using AI.LLM.Agents.Orchestration;
using AI.LLM.Agents.Planning;
using AI.LLM.UnitTests.Fakes;
using Xunit;

namespace AI.LLM.UnitTests;

/// <summary>
/// Приёмка шага плана. Цена ошибки здесь несимметрична: ложный провал гонит шаг на повтор, а
/// затем всю задачу на перепланирование, поэтому оба валидатора склонны принимать и придираются
/// только к явному.
/// </summary>
public class StepValidatorTests
{
    [Theory]
    [InlineData("Error: сервис недоступен")]
    [InlineData("Не удалось открыть файл")]
    [InlineData("Timeout while connecting")]
    [InlineData("")]
    [InlineData("   ")]
    public void DefaultStepValidator_IsSuccess_RejectsShortFailureReport(string answer)
    {
        var validator = new DefaultStepValidator();

        Assert.False(validator.IsSuccess(Step(), Result(answer)));
    }

    [Fact]
    public void DefaultStepValidator_IsSuccess_AcceptsLongAnswerMentioningFailureWordInside()
    {
        // Готовая работа, где слово-маркер встретилось по смыслу. Прежняя версия искала маркеры
        // по всему тексту и объявляла такой ответ провалом.
        var essay = "Рассуждение о пределах автоматизации. " + new string('я', 600)
                    + " Существуют задачи, которые cannot be solved перебором, и это принципиально. "
                    + new string('я', 600);

        Assert.True(new DefaultStepValidator().IsSuccess(Step(), Result(essay)));
    }

    [Fact]
    public void DefaultStepValidator_IsSuccess_RejectsLongAnswerThatOpensWithFailure()
    {
        var answer = "Не удалось выполнить шаг: инструмент вернул ошибку.\n"
                     + "Ниже подробности того, что было предпринято.\n" + new string('я', 1000);

        Assert.False(new DefaultStepValidator().IsSuccess(Step(), Result(answer)));
    }

    [Fact]
    public void DefaultStepValidator_IsSuccess_HonoursCustomMarkers()
    {
        var validator = new DefaultStepValidator(failureMarkers: ["отказано"]);

        Assert.False(validator.IsSuccess(Step(), Result("Отказано в доступе")));

        // Стандартные маркеры заменены, а не дополнены.
        Assert.True(validator.IsSuccess(Step(), Result("Error: что-то пошло не так")));
    }

    [Fact]
    public async Task LlmStepValidator_IsSuccessAsync_ChecksDoneWhenCriterion()
    {
        var llm = new FakeLLMClient().EnqueueText("НЕТ");
        var validator = new LlmStepValidator(llm);

        var step = Step(doneWhen: "в ответе есть готовый текст эссе не короче 2000 знаков");
        bool ok = await validator.IsSuccessAsync(step, Result("Приступаю к написанию эссе."));

        Assert.False(ok);

        // Критерий шага обязан дойти до модели — ради него он и генерировался планировщиком.
        Assert.Contains("не короче 2000 знаков", llm.SentMessages[0][^1].Content!.ToString());
        Assert.Contains("Приступаю к написанию", llm.SentMessages[0][^1].Content!.ToString());
    }

    [Fact]
    public async Task LlmStepValidator_IsSuccessAsync_AcceptsWhenModelConfirms()
    {
        var validator = new LlmStepValidator(new FakeLLMClient().EnqueueText("ДА"));

        Assert.True(await validator.IsSuccessAsync(Step(doneWhen: "есть текст"), Result("вот текст")));
    }

    [Fact]
    public async Task LlmStepValidator_IsSuccessAsync_FallsBackToDescriptionWithoutDoneWhen()
    {
        var llm = new FakeLLMClient().EnqueueText("ДА");
        var step = new PlanStep { Id = "step_0", Description = "написать эссе", DoneWhen = "" };

        await new LlmStepValidator(llm).IsSuccessAsync(step, Result("вот эссе"));

        Assert.Contains("написать эссе", llm.SentMessages[0][^1].Content!.ToString());
    }

    [Fact]
    public async Task LlmStepValidator_IsSuccessAsync_ModelFailureIsNotAVerdict()
    {
        var llm = new FakeLLMClient { BeforeSend = () => throw new InvalidOperationException("сеть лежит") };
        llm.EnqueueText("НЕТ");

        // Сбой хоста модели — не «принят» и не «отклонён»: прежде шаг молча считался принятым. Теперь причина
        // уходит наверх сбоем модели, и итог прогона называет её.
        var error = await Assert.ThrowsAsync<AI.LLM.Clients.Base.LlmRequestException>(
            () => new LlmStepValidator(llm).IsSuccessAsync(Step(doneWhen: "есть текст"), Result("ответ")));
        Assert.Contains("сеть лежит", error.Message);
    }

    [Fact]
    public async Task LlmStepValidator_IsSuccessAsync_RejectsEmptyAnswerWithoutAskingModel()
    {
        var llm = new FakeLLMClient();

        Assert.False(await new LlmStepValidator(llm).IsSuccessAsync(Step(doneWhen: "есть текст"), Result("  ")));
        Assert.Empty(llm.SentMessages);
    }

    /// <summary>
    /// E28 (волна 8), класс случаев: шаг принят только при явном «да». Прежде принимались «Не удовлетворяет»,
    /// «Отклонено», пустой вердикт и всё, где нет подстроки «нет»; «Notably, yes» отвергалось.
    /// </summary>
    [Theory]
    [InlineData("Не удовлетворяет", StepVerdictKind.Unparsed)]
    [InlineData("НЕ соответствует критерию", StepVerdictKind.Unparsed)]
    [InlineData("Отклонено", StepVerdictKind.Unparsed)]
    [InlineData("Это не так", StepVerdictKind.Unparsed)]
    [InlineData("Данные неверны", StepVerdictKind.Unparsed)]
    [InlineData("Result: no", StepVerdictKind.Unparsed)]
    [InlineData("Not satisfied", StepVerdictKind.Unparsed)]
    [InlineData("Rejected", StepVerdictKind.Unparsed)]
    [InlineData("Нет, не удовлетворяет", StepVerdictKind.Unparsed)]
    [InlineData("да, но не удовлетворяет", StepVerdictKind.Unparsed)]
    [InlineData("Yes, but the criterion is not met", StepVerdictKind.Unparsed)]
    [InlineData("Notably, yes", StepVerdictKind.Unparsed)]
    [InlineData("данные", StepVerdictKind.Unparsed)]
    [InlineData("nothing", StepVerdictKind.Unparsed)]
    [InlineData("asdf qwerty", StepVerdictKind.Unparsed)]
    [InlineData("{\"x\":1}", StepVerdictKind.Unparsed)]
    [InlineData("{\"verdict\":\"maybe\"}", StepVerdictKind.Unparsed)]
    [InlineData("{не json", StepVerdictKind.Unparsed)]
    [InlineData("", StepVerdictKind.Unparsed)]
    [InlineData("   ", StepVerdictKind.Unparsed)]
    [InlineData("НЕТ", StepVerdictKind.Rejected)]
    [InlineData("нет.", StepVerdictKind.Rejected)]
    [InlineData("No", StepVerdictKind.Rejected)]
    [InlineData("**no**", StepVerdictKind.Rejected)]
    [InlineData("{\"verdict\":\"no\",\"reason\":\"только план\"}", StepVerdictKind.Rejected)]
    public async Task LlmStepValidator_OnlyExplicitYesIsAccepted_Refusals(string verdict, StepVerdictKind kind)
    {
        var validator = new LlmStepValidator(new FakeLLMClient().EnqueueText(verdict));

        StepVerdict judged = await validator.JudgeAsync(Step(doneWhen: "есть текст"), Result("вот текст"));

        Assert.False(judged.IsAccepted);
        Assert.Equal(kind, judged.Kind);
        Assert.False(string.IsNullOrWhiteSpace(judged.Reason));
        Assert.False(await new LlmStepValidator(new FakeLLMClient().EnqueueText(verdict))
            .IsSuccessAsync(Step(doneWhen: "есть текст"), Result("вот текст")));
    }

    [Theory]
    [InlineData("ДА", true)]
    [InlineData("да", true)]
    [InlineData("Да.", true)]
    [InlineData("«Да»", true)]
    [InlineData("**ДА**", true)]
    [InlineData("yes", true)]
    [InlineData("Yes!", true)]
    [InlineData("{\"verdict\":\"yes\",\"reason\":\"текст есть\"}", false)]
    public async Task LlmStepValidator_ExplicitYes_IsAccepted(string verdict, bool fromText)
    {
        StepVerdict judged = await new LlmStepValidator(new FakeLLMClient().EnqueueText(verdict))
            .JudgeAsync(Step(doneWhen: "есть текст"), Result("вот текст"));

        Assert.Equal(StepVerdictKind.Accepted, judged.Kind);
        Assert.Equal(fromText, judged.FromText);
    }

    [Fact]
    public async Task LlmStepValidator_StructuredVerdict_AsksForSchema_AndReadsReason()
    {
        var llm = new FakeLLMClient().EnqueueText("{\"verdict\":\"no\",\"reason\":\"в ответе план, а не эссе\"}");

        StepVerdict judged = await new LlmStepValidator(llm, null, 4000, structuredVerdict: true)
            .JudgeAsync(Step(doneWhen: "есть эссе"), Result("Сначала напишу план."));

        Assert.Equal(StepVerdictKind.Rejected, judged.Kind);
        Assert.Equal("в ответе план, а не эссе", judged.Reason);
        Assert.False(judged.FromText);
        Assert.Equal("json_schema", llm.SentSettings[0]!.ResponseFormat.Type);
    }

    [Fact]
    public async Task LlmStepValidator_NoCriterion_IsNotChecked_NotAccepted()
    {
        var llm = new FakeLLMClient();

        StepVerdict judged = await new LlmStepValidator(llm)
            .JudgeAsync(new PlanStep { Id = "s", Description = " ", DoneWhen = "" }, Result("ответ"));

        Assert.Equal(StepVerdictKind.NotChecked, judged.Kind);
        Assert.Empty(llm.SentMessages);
    }

    /// <summary>Причина отказа приемки доходит до итога шага и до причины перепланирования.</summary>
    [Fact]
    public async Task PlanningAgent_RejectedStep_CarriesVerdictReason()
    {
        var llm = new FakeLLMClient()
            .EnqueueText("""{"steps":[{"id":"s1","description":"написать эссе","done_when":"есть эссе","depends_on":[]}]}""");
        var judge = new FakeLLMClient().EnqueueText("Не удовлетворяет");
        var steps = new List<StepExecutionResult>();

        PlanningAgent agent = PlanningAgentBuilder.Create()
            .WithLLM(llm)
            .WithStepExecutor((step, query, ct) => Task.FromResult(Result("Сначала напишу план.")))
            .WithLlmStepValidator(judge)
            .WithMaxStepRetries(0)
            .WithMaxReplanAttempts(0)
            .Build();
        agent.OnStepCompleted += (_, step) => steps.Add(step);

        await agent.RunAsync("эссе");

        StepVerdict verdict = Assert.Single(steps).Verdict;
        Assert.Equal(StepVerdictKind.Unparsed, verdict.Kind);
        Assert.Contains("Не удовлетворяет", verdict.Reason);
    }

    private static PlanStep Step(string doneWhen = "результат получен") =>
        new() { Id = "step_0", Description = "сделать дело", DoneWhen = doneWhen };

    private static AgentResult Result(string answer) =>
        new(answer, [], TimeSpan.Zero, new AgentUsage());
}
