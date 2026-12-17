using AI.LLM.Agents.Guards;
using AI.LLM.Agents.Multimodal;
using AI.LLM.Agents.Planning;
using AI.LLM.Agents.Tools;
using AI.LLM.Clients.Base;
using AI.LLM.Core.Abstractions;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Services.LLM;

namespace AI.LLM.Agents.Orchestration;

/// <summary>
/// Fluent-builder для создания <see cref="PlanningAgent"/>.
/// <example>
/// <code>
/// var agent = PlanningAgentBuilder.Create()
///     .WithLLM(llm)
///     .WithTools(myTools)
///     .WithSkills(MySkills.All)
///     .WithSystemPrompt("You are a helpful computer-use agent.")
///     .WithMaxStepRetries(2)
///     .WithMaxReplanAttempts(3)
///     .Build();
///
/// var result = await agent.RunAsync("Открой Notepad и напиши 'Hello'");
/// Console.WriteLine($"Success: {result.Success}, steps: {result.MemoryCells.Count}");
/// </code>
/// </example>
/// </summary>
public sealed class PlanningAgentBuilder
{
    private ILLMClient _llm;
    private readonly List<object> _toolInstances = [];
    private readonly List<Skill> _skills = [];
    private string _systemPrompt = "";
    private IStepValidator _validator;
    private IAsyncStepValidator _asyncValidator;
    private bool _llmValidator;
    private ILLMClient _judge;
    private GenerateSettings _llmValidatorSettings;
    private bool _structuredVerdict;
    private GenerateSettings _plannerSettings;
    private IAgentGuard _guard;
    private IObservationProvider _observer;
    private Func<PlanStep, string, CancellationToken, Task<AgentResult>> _stepExecutor;
    private Func<PlanTree, CancellationToken, Task<PlanTree>> _planApproval;
    private readonly PlanningAgentConfig _config = new();

    private PlanningAgentBuilder() { }

    /// <summary>Начинает конструирование оркестратора.</summary>
    public static PlanningAgentBuilder Create() => new();

    /// <summary>LLM-клиент через интерфейс.</summary>
    public PlanningAgentBuilder WithLLM(ILLMClient llm) { _llm = llm; return this; }

    /// <summary>LLM-клиент через <see cref="LLMBase"/>.</summary>
    [Obsolete("LLMBase устарел: WithLLM(ChatLLMApi) или WithLLM(ILLMClient). Удаление в 5.0.")]
    public PlanningAgentBuilder WithLLM(LLMBase llm) { _llm = llm; return this; }

    /// <summary>LLM-клиент через <see cref="ChatLLMApi"/>, оборачивается в <see cref="LLMBase"/>.</summary>
    public PlanningAgentBuilder WithLLM(ChatLLMApi chatApi) { _llm = chatApi; return this; }

    /// <summary>
    /// Начальные настройки запроса плана; без вызова — прежние температура и предел токенов генератора планов
    /// (см. <see cref="PlanGeneratorConfig.Settings"/>).
    /// </summary>
    public PlanningAgentBuilder WithPlannerSettings(GenerateSettings settings) { _plannerSettings = settings; return this; }

    /// <summary>Регистрирует экземпляр с [AgentTool] методами.</summary>
    public PlanningAgentBuilder WithTools(object instance) { _toolInstances.Add(instance); return this; }

    /// <summary>Добавляет скил для генератора планов.</summary>
    public PlanningAgentBuilder WithSkill(Skill skill) { _skills.Add(skill); return this; }

    /// <summary>Добавляет набор скилов для генератора планов.</summary>
    public PlanningAgentBuilder WithSkills(IEnumerable<Skill> skills) { _skills.AddRange(skills); return this; }

    /// <summary>Системный промпт исполняющего агента.</summary>
    public PlanningAgentBuilder WithSystemPrompt(string prompt) { _systemPrompt = prompt; return this; }

    /// <summary>
    /// Без приемки шага: результат шага идет дальше как есть, с исходом <see cref="StepVerdictKind.Skipped"/>.
    /// Сбой исполнения шага (исключение) по-прежнему ведет на повтор.
    /// </summary>
    /// <remarks>
    /// Без этого вызова построитель, как и прежде, ставит <see cref="DefaultStepValidator"/> (маркеры отказа).
    /// </remarks>
    public PlanningAgentBuilder WithoutStepAcceptance()
    {
        _validator = NoStepAcceptance.Instance;
        _asyncValidator = NoStepAcceptance.Instance;
        _llmValidator = false;
        return this;
    }

    /// <summary>Кастомный валидатор успешности шага.</summary>
    public PlanningAgentBuilder WithStepValidator(IStepValidator validator) { _validator = validator; return this; }

    /// <summary>Кастомная приёмка шага с вводом-выводом (например через модель).</summary>
    public PlanningAgentBuilder WithStepValidator(IAsyncStepValidator validator) { _asyncValidator = validator; return this; }

    /// <summary>
    /// Принимать шаги по их критерию готовности (<see cref="Planning.PlanStep.DoneWhen"/>)
    /// через модель — тем же клиентом, что задан в <c>WithLLM</c>.
    /// </summary>
    /// <param name="settings">Настройки генерации приёмки; <c>null</c> — умеренные значения.</param>
    /// <remarks>
    /// По умолчанию приёмка обходится без модели (<see cref="DefaultStepValidator"/>) и потому
    /// критерий готовности проверить не может — она ловит лишь пустой ответ и явный отказ.
    /// Этот режим стоит одного короткого запроса на шаг и оправдан там, где шаг может «отчитаться»
    /// планом работы вместо самой работы.
    /// </remarks>
    public PlanningAgentBuilder WithLlmStepValidator(GenerateSettings settings = null)
    {
        _llmValidator = true;
        _llmValidatorSettings = settings;
        return this;
    }

    /// <summary>
    /// Принимать шаги по критерию готовности через модель — своим клиентом, а не клиентом планировщика: приемка —
    /// служебный вызов, и ее модель выбирается отдельно (например, дешевая модель-судья).
    /// </summary>
    /// <param name="judge">Клиент модели приемки.</param>
    /// <param name="settings">Настройки генерации приёмки; <c>null</c> — умеренные значения.</param>
    public PlanningAgentBuilder WithLlmStepValidator(ILLMClient judge, GenerateSettings settings = null)
    {
        _judge = judge ?? throw new ArgumentNullException(nameof(judge));
        return WithLlmStepValidator(settings);
    }

    /// <summary>
    /// То же, что <see cref="WithLlmStepValidator(ILLMClient, GenerateSettings)"/>, с выбором формы вердикта.
    /// </summary>
    /// <param name="judge">Клиент модели приемки.</param>
    /// <param name="settings">Настройки генерации приёмки; <c>null</c> — умеренные значения.</param>
    /// <param name="structuredVerdict">
    /// Вердикт по схеме JSON (модель умеет структурированный вывод); <c>false</c> — одно слово текстом.
    /// </param>
    public PlanningAgentBuilder WithLlmStepValidator(ILLMClient judge, GenerateSettings settings, bool structuredVerdict)
    {
        _structuredVerdict = structuredVerdict;
        return WithLlmStepValidator(judge, settings);
    }

    /// <summary>Защитный механизм для исполняющего агента.</summary>
    public PlanningAgentBuilder WithGuard(IAgentGuard guard) { _guard = guard; return this; }

    /// <summary>Поставщик наблюдений (скриншоты, камера) для мультимодального режима.</summary>
    public PlanningAgentBuilder WithObserver(IObservationProvider observer) { _observer = observer; return this; }

    /// <summary>Максимальное число повторных попыток для одного шага (default: 2).</summary>
    public PlanningAgentBuilder WithMaxStepRetries(int n) { _config.MaxStepRetries = n; return this; }

    /// <summary>Максимальное число перепланирований за одну задачу (default: 3).</summary>
    public PlanningAgentBuilder WithMaxReplanAttempts(int n) { _config.MaxReplanAttempts = n; return this; }

    /// <summary>Параллельное выполнение шагов одного яруса (default: false).</summary>
    public PlanningAgentBuilder WithParallelTiers(bool enable = true) { _config.ExecuteParallelTiers = enable; return this; }

    /// <summary>
    /// Свой исполнитель шага вместо встроенного <see cref="Agent"/> — например агент приложения со своими
    /// инструментами, проверками и показом правок. Получает шаг и запрос: цель, итоги принятых шагов, сам
    /// шаг с критерием готовности и, на повторе, отклонённый ответ прошлой попытки.
    /// </summary>
    /// <remarks>
    /// С параллельными ярусами (<see cref="WithParallelTiers"/>) исполнитель зовётся одновременно для
    /// шагов яруса и должен быть к этому готов. Инструменты сборки (<see cref="WithTools"/>) в этом
    /// режиме видит только планировщик.
    /// </remarks>
    public PlanningAgentBuilder WithStepExecutor(Func<PlanStep, string, CancellationToken, Task<AgentResult>> executor)
    {
        _stepExecutor = executor ?? throw new ArgumentNullException(nameof(executor));
        return this;
    }

    /// <summary>
    /// Утверждение плана перед выполнением — первого и каждого перепланированного: вернуть план (можно
    /// поправленный, см. <see cref="PlanGenerator.Arrange"/>) или <c>null</c> — задача останавливается
    /// (<see cref="PlanningAgentResult.Rejected"/>).
    /// </summary>
    public PlanningAgentBuilder WithPlanApproval(Func<PlanTree, CancellationToken, Task<PlanTree>> approve)
    {
        _planApproval = approve ?? throw new ArgumentNullException(nameof(approve));
        return this;
    }

    /// <summary>Строит <see cref="PlanningAgent"/>.</summary>
    public PlanningAgent Build()
    {
        if (_llm is null)
            throw new InvalidOperationException("LLM not configured. Call WithLLM().");

        var memory = new StepMemory();

        // Фабрика, а не готовый агент: перегрузка RunAsync с явным списком инструментов собирает
        // на задачу СВОЙ экземпляр агента (со своим реестром и своей памятью). Реестр агента
        // фиксируется в конструкторе, поэтому подменить инструменты у уже собранного нельзя.
        var agentFactory = BuildAgent;
        var agent = BuildAgent(
            _toolInstances.Count > 0 ? ToolRegistry.FromObjects([.. _toolInstances]) : null,
            memory);

        var plannerBuilder = PlanGeneratorBuilder.Create().WithLLM(_llm).WithSettings(_plannerSettings);
        foreach (var t in _toolInstances) plannerBuilder.WithTools(t);
        foreach (var s in _skills)        plannerBuilder.WithSkill(s);
        var planner = plannerBuilder.Build();

        var asyncValidator = _asyncValidator
            ?? (_llmValidator ? new LlmStepValidator(_judge ?? _llm, _llmValidatorSettings, 4000, _structuredVerdict) : null);

        return new PlanningAgent(
            agent, agentFactory, planner, memory,
            _validator ?? new DefaultStepValidator(),
            asyncValidator,
            _config, _stepExecutor, _planApproval);
    }

    /// <summary>Собирает исполняющий агент с готовым реестром инструментов и памятью шагов.</summary>
    /// <remarks>
    /// Именно реестром, а не экземплярами: инструменты задачи могут быть зарегистрированы с именами
    /// из рантайма (агенты каталога как инструменты), и собрать такой набор из объектов с атрибутами
    /// невозможно.
    /// </remarks>
    private Agent BuildAgent(ToolRegistry registry, StepMemory memory)
    {
        var agentBuilder = AgentBuilder.Create()
            .WithLLM(_llm)
            .WithSystemPrompt(_systemPrompt)
            .WithMemory(memory)
            .WithMaxIterations(30)
            .WithTemperature(0.15);

        if (registry is not null)  agentBuilder.WithToolRegistry(registry);
        if (_guard is not null)    agentBuilder.WithGuard(_guard);
        if (_observer is not null) agentBuilder.WithObserver(_observer);

        return agentBuilder.Build();
    }
}
