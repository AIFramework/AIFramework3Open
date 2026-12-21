using System.Text.RegularExpressions;
using Xunit;

namespace AI.Agents.Interop.Tests;

/// <summary>
/// Храповик механики вызова модели (этап 3, блок Б, С2б): сколько файлов в <c>src</c> несут свою копию механизма.
/// Порог только опускается: число выросло — появилась вторая реализация, число упало — опустите порог здесь же.
/// </summary>
/// <remarks>
/// Признак каждого механизма — текст, без которого копию не написать (заголовок <c>Bearer</c> у своего ключа, цикл с
/// паузой у своего повтора и т. п.). Ищется по исходникам <c>src</c>, без каталогов сборки и тестов. Место, где механизм
/// живет по праву, указано в <see cref="Mechanism.Home"/> и в счет не входит.
/// </remarks>
public sealed class CallMechanicsRatchetTests
{
    /// <summary>Механизм, его признак и порог.</summary>
    public sealed record Mechanism(string Name, string Pattern, int Threshold, string? Home = null, string[]? Scope = null)
    {
        public override string ToString() => Name;
    }

    /// <summary>Механизмы и пороги.</summary>
    public static readonly Mechanism[] Mechanisms =
    [
        // 1. Ключ провайдера: свой заголовок Authorization со своим ключом. Было 7 (клиенты прокси и без прокси, Tavily,
        // FIM, Replicate, эмбеддер и реранкер OpenRouter).
        new("keys", "\"Bearer", Threshold: 0, Home: "src/AI.LLM/Infrastructure/Resilience/ApiKeyPool.cs"),

        // 3. Повторы: свой цикл попыток с паузой. Было 7 (ChatLLMApi, Tavily, эмбеддеры и реранкеры).
        new("retry-loops", @"(?s)\battempt\b.*Task\.Delay\(|Task\.Delay\(.*\battempt\b", Threshold: 0,
            Home: "src/AI.LLM/Infrastructure/Resilience/RetryPolicy.cs"),

        // 3. Повторы: свой разбор Retry-After. Было 3.
        new("retry-after", @"\.Delta is TimeSpan", Threshold: 0, Home: "src/AI.LLM/Infrastructure/Resilience/RetryPolicy.cs"),

        // 3. Повторы и вид сбоя: свое правило по коду ответа («временный ли», «винит ли ключ», «что значит»), в том
        // числе switch по кодам. Было 4 до С2б, затем еще 3 (ApiKeyPool, ModelTranslation, LlmRequestException;
        // реестр № 196) — все читают одну таблицу HttpStatusTable.
        new("transient-status",
            @"(==|!=)\s*HttpStatusCode\.TooManyRequests|\b[45]\d\d\s*(or\b|=>)|\bcode (is|==) [45]\d\d|\[[45]\d\d\] = new",
            Threshold: 0, Home: "src/AI.LLM/Infrastructure/Resilience/HttpStatusTable.cs"),

        // 5. HTTP-клиент провайдера: свой HttpClient или обработчик. Было 11.
        new("http-clients", @"new HttpClient\b|new SocketsHttpHandler\b|new HttpClientHandler\b", Threshold: 0,
            Home: "src/AI.LLM/Infrastructure/Http/ProviderHttpClient.cs"),

        // 5. Срок запроса: свой CancellationTokenSource со сроком-литералом поверх срока клиента (реестр № 196, L9). Было 6 файлов:
        // Infinity-эмбеддер и реранкер, Qwen3-реранкер (5 мин на все попытки поверх 5 мин клиента), BaseLLMServerAPI
        // (90 с поверх 7 мин клиента). Остались 2 файла ChatLLMApi, 3 срока, и каждый — единственный срок своей фазы: чтение ответа
        // токенизации (60 с), получение потока (80 с) и чтение потока (18 мин) — клиент ограничивает только отправку и
        // заголовки.
        new("own-deadlines", @"new CancellationTokenSource\(TimeSpan\.From", Threshold: 2, Scope: ["src/AI.LLM"]),

        // 5. Прокси: свой обработчик с прокси. Было 2 (ProxyHTTPClient, Tavily).
        new("proxy-handlers", @"UseProxy = ", Threshold: 0, Home: "src/AI.LLM/Infrastructure/Http/ProviderHttpClient.cs"),

        // 6. Сбой хоста модели выглядит как успех или как «неверный формат». Было 3 (политики ReAct, приёмка шага).
        new("model-failure-as-success", @"(?s)catch \(Exception[^)]*\)\s*\{(?:(?!catch \().){0,400}?(Malformed\(null\)|return true;)", Threshold: 0,
            Scope: ["src/AI.LLM/Agents", "src/AI.Agents.Interop"]),

        // 7. Вид действия и повторяемость инструмента — два словаря вместо одного описания. Было 2.
        new("split-effects", @"Dictionary<string, ToolIdempotency>", Threshold: 0),

        // 4. Роль вызова движка: роль и клиент порта берутся только в EngineModels (decide — решение хода, judge —
        // приемка шага). Было 2 (ReActRun и PlanningEngineAdapter брали decide на всё).
        new("engine-roles", @"ModelRole\.|AsLlmClient\(", Threshold: 0, Home: "src/AI.Agents.Interop/Engines/EngineModels.cs",
            Scope: ["src/AI.Agents.Interop/Engines"]),

        // Матрица «модель × провайдер» (реестр № 191): выключение на срок — только CooldownPool (ключи, прокси, ячейки).
        new("cooldowns", @"CoolingUntil\s*=[^;\n]*\+", Threshold: 0, Home: "src/AI.LLM/Infrastructure/Resilience/CooldownPool.cs"),

        // Матрица: переход к запасной модели или ячейке — только маршрутизатор матрицы. Было 1 (RoutedModelPort, сведен).
        new("fallback-routing", @"ModelFallback\.TryNext\(", Threshold: 0, Home: "src/AI.Agents.Interop/Models/Routing/MatrixModelPort.cs"),

        // Матрица: зашитые списки провайдеров. Остался 1 — [Obsolete] OpenRouterProviders (удалять — решение владельца).
        new("provider-lists", @"\bRecommendedOrder\b", Threshold: 1),

        // 4. Выбор модели по имени в слое агентов: движки берут модель по роли через IModelPort.
        new("model-by-name", @"\bModelName\b|new ChatLLMApi\(|ModelApi\(", Threshold: 0,
            Scope: ["src/AI.Agents.Interop", "src/AI.Script.Llm", "src/AI.LLM/Agents"]),

        // Поля рассуждения запроса выставляются только в сборке ReasoningSettings (ForRequest, ApplyLevel, ApplyObject,
        // Assign): копия полей рядом поставила бы effort вместе с max_tokens (400 у провайдера). Было 5 (ChatLLMApi.Validate,
        // ModelTranslation.SetReasoning, SendDataLLM, адаптер Semantic Kernel, LLMBase). Присваивание параметра конструктора
        // GenerateSettings и фабрики GenerateSettings.With — вход, а не сборка, и в счет не входит.
        new("reasoning-fields",
            @"\b(ReasoningSettings|ReasoningEffort|MaxReasoningTokens|Effort|Exclude)\s*=(?![=>])(?!\s*reasoningEffort[;,])|new ReasoningSettings\s*\{",
            Threshold: 0, Home: "src/AI.LLM/Core/Models/Common/Requests/ReasoningSendData.cs",
            Scope: ["src/AI.LLM", "src/AI.Agents.Interop"]),

        // Показной текст сбоя (записка MAS 21.12, работа 3, В7): LlmAnswer.FailureText — только фраза LlmFailureTexts.For,
        // сырой текст провайдера и маршрутизатора — в FailureDetail. Было 5 файлов (перевод ответа и исключения, сторож
        // потока, маршрутизатор, разбор JSON, автомат схемы).
        new("raw-failure-text", @"FailureText\s*=(?!=)(?!\s*(LlmFailureTexts\.For\(|null\b|[\w.]+ is \{ \} code \? LlmFailureTexts\.For\())",
            Threshold: 0, Scope: ["src/AI.Agents.Contracts", "src/AI.Agents.Interop"]),
    ];

    public static TheoryData<Mechanism> All()
    {
        var data = new TheoryData<Mechanism>();
        foreach (Mechanism mechanism in Mechanisms)
            data.Add(mechanism);
        return data;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Copies_DoNotGrow(Mechanism mechanism)
    {
        string[] found = Offenders(mechanism);

        Assert.True(found.Length <= mechanism.Threshold,
            $"{mechanism.Name}: {found.Length} мест при пороге {mechanism.Threshold} — появилась ещё одна копия механизма, " +
            "используйте общую реализацию: " + string.Join(", ", found));
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Threshold_FollowsTheCount(Mechanism mechanism)
    {
        string[] found = Offenders(mechanism);

        Assert.True(found.Length >= mechanism.Threshold,
            $"{mechanism.Name}: мест стало {found.Length}, порог {mechanism.Threshold} — опустите порог до {found.Length} " +
            "в CallMechanicsRatchetTests, чтобы копия не вернулась незаметно.");
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Home_HoldsTheMechanism(Mechanism mechanism)
    {
        if (mechanism.Home == null)
            return;

        string path = Path.Combine(Repository.Root, mechanism.Home);
        Assert.True(File.Exists(path), $"{mechanism.Name}: дома механизма {mechanism.Home} нет.");

        // Иначе счёт выше проверял бы пустоту: признак должен находить и саму общую реализацию.
        Assert.Matches(new Regex(mechanism.Pattern, RegexOptions.CultureInvariant), File.ReadAllText(path));
    }

    private static string[] Offenders(Mechanism mechanism)
    {
        var pattern = new Regex(mechanism.Pattern, RegexOptions.CultureInvariant);
        string[] scope = mechanism.Scope ?? ["src"];

        return [.. scope
            .Select(dir => Path.Combine(Repository.Root, dir))
            .Where(Directory.Exists)
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            .Select(Repository.Relative)
            .Where(path => !IsExcluded(path) && path != mechanism.Home)
            .Where(path => pattern.IsMatch(File.ReadAllText(Path.Combine(Repository.Root, path))))
            .Distinct()
            .OrderBy(path => path, StringComparer.Ordinal)];
    }

    private static bool IsExcluded(string path) =>
        path.Split('/').Any(part => part is "bin" or "obj" or "bin-light" or "obj-light" or "Tests" or "artifacts");
}
