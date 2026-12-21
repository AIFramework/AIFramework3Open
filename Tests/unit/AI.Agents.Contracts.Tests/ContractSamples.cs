using System.Text.Json;
using System.Text.Json.Nodes;
using AI.Agents.Contracts.Citations;
using AI.Agents.Contracts.Engines;
using AI.Agents.Contracts.Memory;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Contracts.Runs;
using AI.Agents.Contracts.Tools;

namespace AI.Agents.Contracts.Tests;

/// <summary>
/// Образцы для круга через JSON: по одному или несколько на каждый публичный неабстрактный тип контрактов.
/// </summary>
/// <remarks>
/// Первый образец типа заполняет каждое свойство с init (не null, не пустая коллекция, не false, не ноль) —
/// иначе свойство, которое теряется при чтении, прошло бы незамеченным. Следующие образцы проверяют
/// частные случаи и могут быть заполнены не полностью. Перечисления сюда не входят: тест перебирает
/// все их значения сам. Новый тип без образца роняет тест <see cref="JsonRoundTripTests"/>.
/// </remarks>
internal static class ContractSamples
{
    /// <summary>
    /// Типы, которые несут порты хоста (живые объекты) и поэтому в JSON не пишутся. Тест проверяет, что у
    /// каждого такого типа действительно есть свойство-интерфейс контрактов; данные этих типов вынесены в
    /// отдельные записи и проходят круг сами.
    /// </summary>
    public static readonly IReadOnlyDictionary<Type, string> RuntimeOnly = new Dictionary<Type, string>
    {
        [typeof(EngineInput)] =
            "порты IToolSet, IModelPort, IRunBudget, IStepRunner; данные входа — EngineTask, EngineContext, State, Options",
    };

    /// <summary>
    /// Типы матрицы моделей, которые в JSON не читаются намеренно: ячейку и матрицу создает только
    /// <see cref="ModelMatrix.Load"/> после проверки (иначе политика порядка придумала бы ячейку чтением JSON), а
    /// остальные несут живую ячейку. Тест проверяет, что у ячейки и матрицы нет открытого конструктора, а прочие
    /// типы здесь действительно несут ячейку. Схему ответа так же создает только ее загрузчик.
    /// </summary>
    public static readonly IReadOnlyDictionary<Type, string> LoaderOnly = new Dictionary<Type, string>
    {
        [typeof(ModelCell)] = "создает только ModelMatrix.Load",
        [typeof(ModelMatrix)] = "создает только ModelMatrix.Load; данные — JSON раздела aif",
        [typeof(OrderRequest)] = "несет ячейки (CellCandidate)",
        [typeof(CellCandidate)] = "несет ячейку",
        [typeof(CellMeasurement)] = "несет ячейку",
        [typeof(ChainRow)] = "создает только ModelMatrix.ChainFor; несет ячейки",
        [typeof(ResponseSchema)] = "создает только ResponseSchema.Load после проверки ключевых слов; данные — сама JSON Schema",
    };

    /// <summary>
    /// Взаимоисключающие свойства: заполнить их все в одном образце нельзя по правилу типа. Первый образец
    /// заполняет одно из группы, остальные свойства группы должны быть заполнены в следующих образцах.
    /// </summary>
    public static readonly IReadOnlyDictionary<Type, string[]> Exclusive = new Dictionary<Type, string[]>
    {
        [typeof(AgentInstructions)] = [nameof(AgentInstructions.Key), nameof(AgentInstructions.Text)],
        [typeof(MessagePart.Audio)] = [nameof(MessagePart.Audio.Data), nameof(MessagePart.Audio.Uri)],
    };

    /// <summary>Образцы по типам.</summary>
    public static IReadOnlyDictionary<Type, Func<object>[]> All { get; } = new Dictionary<Type, Func<object>[]>
    {
        // Tools
        [typeof(About)] =
        [
            () => FullAbout(),
            () => About.FromText("Одна строка описания"),
        ],
        [typeof(ToolSpec)] = [() => FullSpec()],
        [typeof(ToolCall)] =
        [
            () => FullCall(),
            () => new ToolCall { Id = "call_2", Name = "search", Arguments = Json("\"не JSON: строка как есть\"") },
        ],
        [typeof(ToolResult)] = [() => FullResult()],
        [typeof(ToolUpdate.Progress)] = [() => FullProgress()],
        [typeof(ToolUpdate.Final)] = [() => new ToolUpdate.Final { Result = FullResult() }],
        [typeof(ToolContext)] = [() => new ToolContext { RunId = "run-1", Path = FullPath() }],
        [typeof(ToolFile)] = [() => FullFile()],
        [typeof(Origin)] =
        [
            () => new Origin { Kind = OriginKind.External, Address = "https://example.org/page" },
            () => new Origin { Kind = OriginKind.Trusted },
        ],

        // Citations
        [typeof(Citation)] = [() => FullCitation()],
        [typeof(SourceLocation)] =
        [
            () => FullLocation(),
            () => new SourceLocation { Path = [FullSegment()], Page = 1 },
            () => new SourceLocation { Path = [], Lines = new LineRange { Start = 5, End = 5 } },
            () => new SourceLocation { Time = new TimeInterval { Start = TimeSpan.Zero, End = TimeSpan.Zero } },
        ],
        [typeof(LocationSegment)] =
        [
            () => FullSegment(),
            () => new LocationSegment { Kind = LocationSegment.Kinds.Slide, Index = 3 },
            () => new LocationSegment { Kind = LocationSegment.Kinds.Sheet, Id = "Итоги" },
        ],
        [typeof(LineRange)] = [() => new LineRange { Start = 10, End = 12 }],
        [typeof(TimeInterval)] =
        [
            () => new TimeInterval { Start = TimeSpan.FromSeconds(83.5), End = TimeSpan.FromMinutes(2) },
        ],
        [typeof(RelativeRect)] =
        [
            () => FullRect(),
            () => new RelativeRect { X = 0, Y = 0, Width = 1, Height = 1 },
        ],

        // Engines
        [typeof(StepPath)] = [() => FullPath(), () => new StepPath { Tier = 1 }],
        [typeof(StopCode)] = [() => StopCode.StepLimit, () => new StopCode("my_reason")],
        [typeof(AgentRef)] =
        [
            () => new AgentRef { Id = "writer", Version = 3 },
            () => new AgentRef { Id = "writer" },
        ],
        [typeof(AgentDefinition)] = [() => FullAgent(), () => MinimalAgent()],
        [typeof(AgentInstructions)] =
        [
            () => AgentInstructions.FromKey("prompts/contract-analyst"),
            () => AgentInstructions.FromText("Отвечай по договору, цитируй пункты"),
        ],
        [typeof(EngineChoice)] =
        [
            () => new EngineChoice { Key = "react", Options = Obj("""{"maxThoughts":3}""") },
            () => new EngineChoice { Key = "direct" },
        ],
        [typeof(AgentLimits)] =
        [
            () => FullLimits(),
            () => new AgentLimits { Steps = 5 },
        ],
        [typeof(RunLimits)] =
        [
            () => new RunLimits { Steps = 30, Tokens = 200_000, Cost = 0.5m, ModelCalls = 40, Duration = TimeSpan.FromMinutes(10) },
            () => new RunLimits { Tokens = 1000 },
        ],
        [typeof(InputField)] = [() => FullField()],
        [typeof(Question)] = [() => FullQuestion()],
        [typeof(Answer)] = [() => FullAnswer()],
        [typeof(EngineTask)] = [() => FullTask()],
        [typeof(EngineContext)] = [() => FullContext()],
        [typeof(EngineResult)] = [() => FullEngineResult()],

        // Runs
        [typeof(RunState)] =
        [
            () => FullRun(),
            () => new RunState
            {
                Id = "run-2",
                Agent = new AgentRef { Id = "writer" },
                Task = new EngineTask { Text = "Короткая задача" },
                Status = RunStatus.Queued,
                Updated = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero),
            },
        ],
        [typeof(EffectRecord)] = [() => FullEffect()],
        [typeof(EngineEvent.Step)] = [() => new EngineEvent.Step { Path = FullPath(), Thought = "Нужно найти курс" }],
        [typeof(EngineEvent.ToolStarted)] = [() => new EngineEvent.ToolStarted { Path = FullPath(), Call = FullCall() }],
        [typeof(EngineEvent.ToolProgress)] =
        [
            () => new EngineEvent.ToolProgress { Path = FullPath(), Call = FullCall(), Update = FullProgress() },
        ],
        [typeof(EngineEvent.ToolFinished)] =
        [
            () => new EngineEvent.ToolFinished { Path = FullPath(), Call = FullCall(), Result = FullResult() },
        ],
        [typeof(EngineEvent.Text)] = [() => new EngineEvent.Text { Chunk = "Курс на сегодня" }],
        [typeof(EngineEvent.Reasoning)] = [() => new EngineEvent.Reasoning { Chunk = "Сначала поиск" }],
        [typeof(EngineEvent.Spent)] = [() => new EngineEvent.Spent { Usage = FullUsage() }],
        [typeof(EngineEvent.Saved)] = [() => new EngineEvent.Saved { Path = FullPath(), State = Obj("""{"step":2}""") }],
        [typeof(EngineEvent.Finished)] = [() => new EngineEvent.Finished { Result = FullEngineResult() }],

        // Models
        [typeof(ModelRole)] = [() => ModelRole.Decide, () => new ModelRole("extract")],
        [typeof(StreamWatch)] =
        [
            () => new StreamWatch { FirstChunk = TimeSpan.FromSeconds(20), Idle = TimeSpan.FromSeconds(60) },
            () => new StreamWatch { FirstChunk = TimeSpan.FromSeconds(5) },
        ],
        [typeof(ModelCapabilities)] =
        [
            () => new ModelCapabilities
            {
                ToolCalling = true, Images = true, Audio = true, StructuredOutput = true, Streaming = true,
                ContextTokens = 128000,
            },
        ],
        [typeof(MessagePart.Text)] = [() => FullTextPart()],
        [typeof(MessagePart.Image)] = [() => FullImagePart()],
        [typeof(MessagePart.Audio)] = [() => AudioWithData(), () => AudioWithUri()],
        [typeof(ModelMessage)] = [() => FullMessage()],
        [typeof(ModelAsk)] = [() => FullAsk()],
        [typeof(ModelUsage)] = [() => FullUsage()],
        [typeof(SchemaIssue)] =
        [
            () => FullSchemaIssue(),
            () => new SchemaIssue { Path = "$.code", Keyword = "required", Expected = "обязательное поле" },
        ],
        [typeof(StructuredOutcome)] =
        [
            () => FullStructured(),
            () => new StructuredOutcome { Delivery = SchemaDelivery.NativeSchema },
        ],

        // Models.Routing
        [typeof(CellPrice)] = [() => new CellPrice { InputPer1M = 0.10m, CachedInputPer1M = 0.025m, OutputPer1M = 0.40m, Currency = "USD" }],
        [typeof(CellAdmission)] =
        [
#pragma warning disable CS0618 // образец заполняет и устаревшие свойства: JSON старой книги читается до 5.0
            () => new CellAdmission { MaxCostPerCall = 0.05m, Roles = ["decide"], TaskKinds = ["extract"] },
#pragma warning restore CS0618
            () => new CellAdmission(),
        ],
        [typeof(MatrixMode)] =
        [
            () => new MatrixMode { Name = "work", OutboundAllowed = true },
            () => new MatrixMode { Name = "contour", OutboundAllowed = false },
        ],
        [typeof(MatrixProvider)] =
        [
            () => new MatrixProvider { Name = "beta", Outbound = true, Modes = ["personal", "work"] },
            () => new MatrixProvider { Name = "local", Outbound = false, Modes = ["work", "contour"] },
        ],
        [typeof(CellCooldown)] = [() => new CellCooldown { FailuresBeforeCooldown = 3, Cooldown = TimeSpan.FromMinutes(2) }],
        [typeof(MatrixIssue)] = [() => FullIssue()],
        [typeof(MatrixValidation)] = [() => new MatrixValidation { Errors = [FullIssue()], Warnings = [FullIssue() with { Kind = MatrixIssueKind.MixedCurrency }] }],
        [typeof(CellStats)] =
        [
            () => new CellStats { Calls = 12, FailureRate = 0.25, TimeToFirstToken = TimeSpan.FromMilliseconds(420), TokensPerSecond = 61.5, MeanCost = 0.0021m },
            () => new CellStats { Calls = 5, FailureRate = 0 },
        ],
        [typeof(CellState)] =
        [
            () => new CellState { Available = true, IsProbe = true, ConsecutiveFailures = 2, CoolingUntil = Moment },
            () => new CellState { ConsecutiveFailures = 0 },
        ],
        [typeof(RoutingDecision)] =
        [
            () => new RoutingDecision
            {
                At = Moment, Role = ModelRole.Decide, ModelId = "m-small", Offered = ["m-small@alpha", "m-small@beta"],
                Ordered = ["m-small@beta", "m-small@alpha"], Refusal = PolicyRefusal.Timeout, PolicyAsked = true,
                ChainTaskKind = "extract",
            },
        ],
        [typeof(RoutingOutcome)] = [() => FullRouting()],
        [typeof(ShownModel)] = [() => FullShown()],
        [typeof(CallRecord)] =
        [
            () => new CallRecord
            {
                At = Moment, Role = ModelRole.Decide, Mode = "work", TaskKind = "extract", ChainTaskKind = "extract",
                Status = LlmStatus.Failed, Failure = LlmFailure.SchemaViolation, Structured = FullStructured(),
                Shown = FullCallShown(), Service = FullCallService(),
            },
            () => new CallRecord
            {
                At = Moment, Role = ModelRole.Decide, Mode = "work", Status = LlmStatus.Failed,
                Shown = new CallShown(), Service = new CallService { Attempts = [] },
            },
        ],
        [typeof(CallShown)] = [() => FullCallShown(), () => new CallShown()],
        [typeof(CallService)] = [() => FullCallService(), () => new CallService { Attempts = [] }],
        [typeof(CallAttempt)] =
        [
            () => FullAttempt(),
            () => new CallAttempt { Cell = "m-small@alpha", Status = LlmStatus.Ok },
        ],
        [typeof(LlmAnswer)] =
        [
            () => FullAnswerOfModel(),
            () => new LlmAnswer { Status = LlmStatus.Failed, Failure = LlmFailure.ContextOverflow },
        ],
        [typeof(LlmChunk.Text)] = [() => new LlmChunk.Text { Chunk = "Курс " }],
        [typeof(LlmChunk.Reasoning)] = [() => new LlmChunk.Reasoning { Chunk = "Сначала поиск" }],
        [typeof(LlmChunk.Final)] = [() => new LlmChunk.Final { Answer = FullAnswerOfModel() }],

        // Memory
        [typeof(MemoryScope)] =
        [
            () => FullScope(),
            () => new MemoryScope { Owner = "user-7" },
        ],
        [typeof(MemoryEpisode)] =
        [
            () => FullEpisode(),
            () => new MemoryEpisode { Id = "edit-3", Actor = MemoryActor.User, At = Moment },
        ],
        [typeof(MemoryWrite)] =
        [
            () => FullWrite(),
            () => new MemoryWrite { Scope = FullScope(), Episode = FullEpisode() },
        ],
        [typeof(MemoryChange)] =
        [
            () => FullChange(),
            () => new MemoryChange { Op = MemoryOp.Add, Fact = SaidFact() },
            () => new MemoryChange { Op = MemoryOp.Confirm, Target = "fact-12" },
        ],
        [typeof(MemoryObject)] =
        [
            () => FullObject(),
            () => new MemoryObject { Id = "obj-9", Name = "Тетя Маша" },
        ],
        [typeof(MemoryFact)] =
        [
            () => FullFact(),
            () => SaidFact(),
            () => new MemoryFact
            {
                Id = "fact-30",
                Subject = FullObject(),
                Property = "mem:wheels",
                Value = "4",
                Source = ValueSource.Kind,
            },
        ],
        [typeof(MemoryOutcome)] =
        [
            () => FullOutcome(),
            () => new MemoryOutcome { Fact = SaidFact(), Verdict = MemoryVerdict.Written },
        ],
        [typeof(MemoryWriteResult)] =
        [
            () => new MemoryWriteResult
            {
                Status = MemoryStatus.Partial,
                Outcomes = [FullOutcome()],
                Problems = ["Очередь предложений не ответила"],
            },
            () => new MemoryWriteResult { Status = MemoryStatus.Ok, Outcomes = [] },
        ],
        [typeof(MemoryAsk)] = [() => new MemoryAsk { Scope = FullScope(), Task = "Подбери шины", Budget = 1200 }],
        [typeof(MemoryPick)] =
        [
            () => new MemoryPick { Fact = "fact-12", Channel = MemoryPick.Channels.Meaning, Score = 0.82 },
            () => new MemoryPick { Fact = "fact-1", Channel = MemoryPick.Channels.Profile },
        ],
        [typeof(MemoryView)] =
        [
            () => new MemoryView
            {
                Status = MemoryStatus.Partial,
                Profile = [SaidFact()],
                Focus = [FullFact()],
                Others = [new MemoryObject { Id = "obj-9", Name = "Тетя Маша" }],
                Trace = [new MemoryPick { Fact = "fact-12", Channel = MemoryPick.Channels.Words, Score = 3.5 }],
                Problems = ["Поиск по смыслу не ответил"],
            },
            () => new MemoryView { Status = MemoryStatus.Failed, Profile = [], Focus = [], Others = [], Trace = [] },
        ],
    };

    /// <summary>JSON-элемент, не зависящий от документа.</summary>
    public static JsonElement Json(string text)
    {
        using JsonDocument document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Объект JSON.</summary>
    public static JsonObject Obj(string text) => JsonNode.Parse(text)!.AsObject();

    private static readonly DateTimeOffset Moment = new(2026, 11, 21, 10, 30, 0, TimeSpan.FromHours(3));

    private static MemoryScope FullScope() => new() { Owner = "user-7", Project = "garage", Chat = "chat-42" };

    private static MemoryEpisode FullEpisode() => new()
    {
        Id = "turn-118",
        Actor = MemoryActor.User,
        At = Moment,
        Text = "Я продал «Ниву», теперь езжу на «Тигуане».",
        Read = [FullCitation()],
    };

    private static MemoryObject FullObject() => new() { Id = "obj-3", Name = "Тигуан", Kind = "kind:car" };

    private static MemoryFact FullFact() => new()
    {
        Id = "fact-12",
        Subject = new MemoryObject { Id = "obj-1", Name = "Владелец", Kind = "kind:person" },
        Property = "mem:drives",
        Value = "Тигуан",
        Target = FullObject(),
        Source = ValueSource.Derived,
        ValidFrom = new DateOnly(2026, 10, 1),
        ValidTo = new DateOnly(2026, 12, 31),
        Recorded = Moment,
        Episodes = ["turn-118"],
        Premises = ["fact-10", "fact-11"],
        Quote = "теперь езжу на «Тигуане»",
    };

    private static MemoryFact SaidFact() => new()
    {
        Subject = new MemoryObject { Id = "obj-1", Name = "Владелец" },
        Property = "mem:prefers",
        Value = "зимние шины с шипами",
        Source = ValueSource.Said,
        Episodes = ["turn-118"],
        Quote = "люблю шипы",
    };

    private static MemoryChange FullChange() => new()
    {
        Op = MemoryOp.Revise,
        Fact = FullFact(),
        Target = "fact-7",
        Reason = "Машина продана",
    };

    private static MemoryWrite FullWrite() => new()
    {
        Scope = FullScope(),
        Episode = FullEpisode(),
        Changes = [FullChange(), new MemoryChange { Op = MemoryOp.Retire, Target = "fact-5", Reason = "Устарело" }],
        Withdraw = ["turn-90"],
    };

    private static MemoryOutcome FullOutcome() => new()
    {
        Fact = FullFact(),
        Verdict = MemoryVerdict.Revised,
        Reason = "Новое значение закрыло старое",
        Existing = "fact-7",
    };

    private static About FullAbout() => new()
    {
        Does = "Ищет курс валют на дату",
        DoesNot = "Не конвертирует суммы",
        Rules = "Дата в формате ISO 8601",
        Examples = ["курс евро на 2026-11-19"],
        Guardrails = "Курс справочный",
    };

    private static ToolSpec FullSpec() => new()
    {
        Name = "get_rate",
        Description = "Курс валюты на дату",
        Parameters = Json("""{"type":"object","properties":{"code":{"type":"string"}},"required":["code"]}"""),
        Action = ToolAction.Read,
        Idempotency = ToolIdempotency.Idempotent,
        Group = "finance",
        About = FullAbout(),
    };

    private static ToolCall FullCall() => new()
    {
        Id = "call_1",
        Name = "get_rate",
        Arguments = Json("""{"code":"EUR"}"""),
        EffectKey = "get_rate:{\"code\":\"EUR\"}",
    };

    private static ToolFile FullFile() => new()
    {
        ContentType = "image/png",
        Name = "screen.png",
        Uri = "file:///tmp/screen.png",
        Content = [0x89, 0x50, 0x4E, 0x47],
        ShowToModel = true,
    };

    private static Citation FullCitation() => new()
    {
        Kind = CitationKind.Web,
        Title = "Курсы валют",
        Quote = "EUR 101,5",
        Url = "https://example.org/copy",
        Claim = "Евро стоит 101,5",
        Verified = true,
        Prefix = "курс ",
        Suffix = " руб.",
        Location = FullLocation(),
        At = 42,
        Start = 10,
        End = 30,
        Site = "https://example.org/rates",
        Step = 2,
        Taken = new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.FromHours(3)),
        Basis = [new Citation { Kind = CitationKind.Calculation, Title = "Расчет", Quote = "a + b" }],
    };

    /// <summary>Место из двух сегментов пути со всеми частями.</summary>
    public static SourceLocation FullLocation() => new()
    {
        Path =
        [
            new LocationSegment { Kind = LocationSegment.Kinds.Slide, Index = 3 },
            FullSegment(),
        ],
        Page = 2,
        Lines = new LineRange { Start = 10, End = 12 },
        Time = new TimeInterval { Start = TimeSpan.FromSeconds(5), End = TimeSpan.FromSeconds(9.25) },
        Rect = FullRect(),
    };

    private static LocationSegment FullSegment() => new()
    {
        Kind = LocationSegment.Kinds.Image,
        Index = 2,
        Id = "shape-17",
    };

    private static RelativeRect FullRect() => new() { X = 0.1, Y = 0.25, Width = 0.9, Height = 0.5 };

    private static AgentLimits FullLimits() => new()
    {
        Steps = 20,
        Cost = 1.5m,
        Duration = TimeSpan.FromMinutes(10),
    };

    /// <summary>Запись агента со всеми полями.</summary>
    public static AgentDefinition FullAgent() => new()
    {
        Id = "contract-analyst",
        Version = 4,
        Name = "Аналитик договоров",
        Role = "Разбирает договоры поставки и находит риски",
        About = FullAbout(),
        Tools = ["get_rate", "finance"],
        Engine = new EngineChoice { Key = "react", Options = Obj("""{"maxThoughts":3}""") },
        Model = ModelRole.Judge,
        Limits = FullLimits(),
        Instructions = AgentInstructions.FromKey("prompts/contract-analyst"),
        Inputs = [FullField()],
        Agents = [new AgentRef { Id = "writer", Version = 3 }],
        Output = ["text", "table"],
        Acceptance = "contract-checks",
    };

    /// <summary>Запись агента только с обязательными полями.</summary>
    public static AgentDefinition MinimalAgent() => new()
    {
        Id = "echo",
        Version = 1,
        Name = "Эхо",
        Role = "Повторяет задачу своими словами",
        About = new About { Does = "Пересказывает задачу своими словами", DoesNot = "Не решает задачу и не ищет сведений" },
        Tools = [],
    };

    private static InputField FullField() => new()
    {
        Key = "currency",
        Text = "Какая валюта?",
        Choices = ["EUR", "USD"],
    };

    private static EffectRecord FullEffect() => new()
    {
        Key = "3f2a9c0d1e4b5a6f7081928374655647382910abcdef0123456789abcdef0123",
        Tool = "send_mail",
        Result = FullResult(),
    };

    private static RunState FullRun() => new()
    {
        Id = "run-1",
        Agent = new AgentRef { Id = "mailer", Version = 4 },
        Task = FullTask(),
        Status = RunStatus.AwaitsUser,
        Updated = new DateTimeOffset(2026, 11, 20, 12, 30, 0, TimeSpan.FromHours(3)),
        EngineState = new JsonObject { ["step"] = 3, ["pending"] = "send_mail" },
        Question = FullQuestion(),
        Effects = [FullEffect(), new EffectRecord { Key = "k2", Tool = "draft", Result = new ToolResult { Status = ToolStatus.Unknown, Text = "начат", Origin = new Origin { Kind = OriginKind.Trusted } } }],
    };

    private static Question FullQuestion() => new()
    {
        Id = "q-1",
        Kind = QuestionKind.Confirm,
        Text = "Отправить письмо?",
        AskedBy = "run-child-7",
        Fields = [FullField()],
        EffectKey = "send_mail:abc",
        Action = ToolAction.Irreversible,
        Target = "boss@example.org",
    };

    private static Answer FullAnswer() => new()
    {
        QuestionId = "q-1",
        Values = new Dictionary<string, JsonElement>
        {
            ["currency"] = Json("\"EUR\""),
            ["amount"] = Json("100.5"),
            ["sites"] = Json("""["a","b"]"""),
            ["range"] = Json("""{"from":1,"to":2}"""),
        },
        Confirmed = true,
    };

    private static ToolResult FullResult() => new()
    {
        Status = ToolStatus.AwaitsUser,
        Text = "Нужно согласие",
        Origin = new Origin { Kind = OriginKind.External, Address = "https://example.org" },
        ErrorCode = "needs_confirm",
        Data = Json("""{"rate":101.5}"""),
        Files = [FullFile()],
        Evidence = [FullCitation()],
        Question = FullQuestion(),
        Raised = ToolAction.Irreversible,
        EndsRun = true,
        Handle = "task-17",
    };

    private static ToolUpdate.Progress FullProgress() => new()
    {
        Message = "Открываю страницу",
        Data = Json("""{"percent":40}"""),
    };

    private static StepPath FullPath() => new() { Tier = 3, Branch = "b2", Child = "run-child-7" };

    private static EngineTask FullTask() => new()
    {
        Text = "Найди курс евро",
        Deliverable = "Одно число",
        Remarks = ["Нет источника"],
        Answer = FullAnswer(),
    };

    private static ModelUsage FullUsage() =>
        new() { InputTokens = 1200, OutputTokens = 300, CachedInputTokens = 900, ReasoningTokens = 120, Cost = 0.0042m };

    private static MessagePart.Text FullTextPart() => new()
    {
        Origin = new Origin { Kind = OriginKind.Trusted, Address = "host" },
        Content = "Привет",
    };

    private static MessagePart.Image FullImagePart() => new()
    {
        Origin = new Origin { Kind = OriginKind.External, Address = "https://example.org/a.png" },
        ContentType = "image/png",
        Data = [1, 2, 3],
        Uri = "https://example.org/a.png",
    };

    /// <summary>Звук байтами.</summary>
    public static MessagePart.Audio AudioWithData() => new()
    {
        Origin = new Origin { Kind = OriginKind.Trusted, Address = "microphone" },
        ContentType = "audio/wav",
        Data = [0x52, 0x49, 0x46, 0x46],
    };

    /// <summary>Звук по адресу.</summary>
    public static MessagePart.Audio AudioWithUri() => new()
    {
        Origin = new Origin { Kind = OriginKind.External, Address = "https://example.org/call.mp3" },
        ContentType = "audio/mpeg",
        Uri = "https://example.org/call.mp3",
    };

    private static ModelMessage FullMessage() => new()
    {
        Role = MessageRole.Assistant,
        Parts = [FullTextPart(), FullImagePart(), AudioWithData()],
        ToolCalls = [FullCall()],
        ToolCallId = "call_0",
        Cache = true,
    };

    private static EngineContext FullContext() => new()
    {
        Instructions = "Отвечай кратко",
        History = [FullMessage()],
        Files = [FullFile()],
    };

    private static EngineResult FullEngineResult() => new()
    {
        Status = EngineStatus.Incomplete,
        StopCode = StopCode.StepLimit,
        Text = "Частичный ответ",
        Payload = Json("""{"rows":3}"""),
        Evidence = [FullCitation()],
        Files = [FullFile()],
        Unfinished = ["Сверить второй источник"],
        Question = FullQuestion(),
        Usage = FullUsage(),
        State = Obj("""{"trace":[1,2]}"""),
    };

    private static ModelAsk FullAsk() => new()
    {
        Role = ModelRole.Decide,
        Messages = [FullMessage()],
        ToolMode = ToolMode.Named,
        Tools = [FullSpec()],
        ToolName = "get_rate",
        Schema = Json("""{"type":"object"}"""),
        SchemaName = "rate",
        Delivery = SchemaDelivery.ToolCall,
        MaxTokens = 512,
        TaskKind = "extract",
        Mode = "work",
        Temperature = 0.2,
        Reasoning = ReasoningLevel.Low,
    };

    private static LlmAnswer FullAnswerOfModel() => new()
    {
        Status = LlmStatus.Failed,
        Text = "Частично",
        Reasoning = "Думаю",
        ToolCalls = [FullCall()],
        Failure = LlmFailure.RateLimit,
        FailureText = "Модель Small: превышен предел частоты запросов",
        FailureDetail = "429: слишком часто",
        Shown = FullShown(),
        RetryAfter = TimeSpan.FromSeconds(20),
        Model = "provider/model-1",
        Usage = FullUsage(),
        Routing = FullRouting(),
        Structured = FullStructured(),
    };

    private static ShownModel FullShown() => new() { Id = "small", Name = "Small" };

    private static CallShown FullCallShown() => new() { Model = FullShown(), Text = "Модель Small: ответ не подошел схеме" };

    private static CallService FullCallService() => new()
    {
        Cell = "m-small@alpha", ProviderModel = "provider/model-1", Detail = "ответ не подошел схеме: $.code", Attempts = [FullAttempt()],
    };

    private static CallAttempt FullAttempt() => new()
    {
        Cell = "m-small@alpha", Status = LlmStatus.Failed, Failure = LlmFailure.SchemaViolation, Structured = FullStructured(),
        Detail = "ответ не подошел схеме: $.code",
    };

    private static StructuredOutcome FullStructured() => new()
    {
        SchemaName = "rate", Delivery = SchemaDelivery.ToolCall, Retried = true, Issues = [FullSchemaIssue()],
    };

    private static SchemaIssue FullSchemaIssue() => new()
    {
        Path = "$.code", Keyword = "enum", Expected = "одно из [USD, EUR]", Actual = "RUB",
    };

    private static RoutingOutcome FullRouting() =>
        new() { Cell = "m-small@alpha", Marks = [RoutingMark.SubstitutionUnchecked], ChainTaskKind = "extract" };

    private static MatrixIssue FullIssue() => new()
    {
        Kind = MatrixIssueKind.Contradiction, Path = "$.aif.models.m-small.cells[0].contextWindow", Message = "Окно контекста должно быть больше нуля.",
    };
}
