using System.Text;
using System.Text.Json;
using AI.Algorithms.EWG;
using AI.Algorithms.GraphStructure;
using AI.LLM.Agents.Tools;
using AI.LLM.Core;
using AI.LLM.Core.Abstractions;
using AI.LLM.Core.Models.Common.Messages;
using AI.LLM.Core.Models.Common.Messages.Content;
using AI.LLM.Core.Models.Common.Requests;
using AI.LLM.Core.Models.Common.Responses;
using Serilog;

namespace AI.LLM.Agents.Planning;

/// <summary>
/// Генератор планов на основе LLM с ярусной декомпозицией алгоритмом Кана.
/// <para>
/// Цикл: Задача + скилы + инструменты -> LLM (JSON) -> парсинг -> DAG ->
/// <see cref="TopologicalSort"/> -> ярусы (<see cref="PlanTier"/>).
/// </para>
/// </summary>
public sealed class PlanGenerator
{
    private readonly ILLMClient _llm;
    private readonly ToolRegistry _tools;
    private readonly List<Skill> _skills;
    private readonly PlanGeneratorConfig _config;

    internal PlanGenerator(ILLMClient llm, ToolRegistry tools,
        IReadOnlyList<Skill> skills, PlanGeneratorConfig config)
    {
        _llm = llm ?? throw new ArgumentNullException(nameof(llm));
        _tools = tools;
        _skills = skills != null ? [.. skills] : [];
        _config = config ?? new PlanGeneratorConfig();
    }

    /// <summary>
    /// Генерирует план выполнения задачи через LLM, разбивает на ярусы алгоритмом Кана.
    /// </summary>
    public Task<PlanTree> GenerateAsync(
        string goal,
        IReadOnlyList<Skill> additionalSkills = null,
        CancellationToken ct = default)
        => GenerateAsync(goal, additionalSkills, null, ct);

    /// <summary>
    /// Генерирует план, используя инструменты <paramref name="toolsOverride"/> вместо заданных
    /// при сборке генератора.
    /// </summary>
    /// <param name="toolsOverride">
    /// Инструменты текущей задачи. <c>null</c> — берутся инструменты сборки. Пустой реестр —
    /// осознанное «инструментов нет»: план будет из шагов без привязки к <c>tool</c>.
    /// </param>
    /// <remarks>
    /// Перекрытие пер-задачное и НЕ меняет состояние генератора: один экземпляр можно звать
    /// параллельно с разными наборами инструментов. Набор обязан совпадать с тем, что реально
    /// доступно исполнителю, — иначе планировщик назначит шаг на инструмент, которого у
    /// исполняющего агента нет.
    /// </remarks>
    public async Task<PlanTree> GenerateAsync(
        string goal,
        IReadOnlyList<Skill> additionalSkills,
        ToolRegistry toolsOverride,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(goal))
            throw new ArgumentException("Задача не может быть пустой.", nameof(goal));

        var usage = new AgentUsage();
        var allSkills = CombineSkills(additionalSkills);
        var tools = toolsOverride ?? _tools;

        // Строгая схема закрывает перечень инструментов на декодере. Провайдер без поддержки
        // схем отвечает ошибкой или пустотой, а не планом: тогда тот же вопрос идёт свободным
        // JSON, как и раньше, чтобы недоступность схемы не оставила ход без плана.
        var strict = _config.StrictSchema && tools is { Count: > 0 };
        var steps = await AskAsync(goal, allSkills, tools, strict, usage, ct).ConfigureAwait(false);

        if (steps.Count == 0 && strict)
        {
            Log.Warning("PlanGenerator: со строгой схемой плана нет — повтор свободным JSON");
            steps = await AskAsync(goal, allSkills, tools, strict: false, usage, ct).ConfigureAwait(false);
        }

        if (steps.Count == 0)
            return new PlanTree(goal, [], [], false, usage);

        var (tiers, hasCycle) = BuildTiers(steps);

        return new PlanTree(goal, steps, tiers, hasCycle, usage);
    }

    /// <summary>
    /// Дерево из готовых шагов — например плана, поправленного пользователем перед утверждением:
    /// ярусы заново по зависимостям. Зависимость от удалённого шага не учитывается.
    /// </summary>
    /// <param name="goal">Задача плана.</param>
    /// <param name="steps">Шаги; их ярусы (<see cref="PlanStep.Tier"/>) пересчитываются.</param>
    /// <param name="usage">Расход генерации исходного плана; <c>null</c> — пустой.</param>
    public static PlanTree Arrange(string goal, IReadOnlyList<PlanStep> steps, AgentUsage usage = null)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var list = steps.ToList();
        if (list.Count == 0)
            return new PlanTree(goal, [], [], false, usage ?? new AgentUsage());
        var (tiers, hasCycle) = BuildTiers(list);
        return new PlanTree(goal, list, tiers, hasCycle, usage ?? new AgentUsage());
    }

    /// <summary>Один вопрос модели и разбор шагов; пусто — ответа нет или он непригоден.</summary>
    private async Task<List<PlanStep>> AskAsync(
        string goal, List<Skill> skills, ToolRegistry tools, bool strict, AgentUsage usage, CancellationToken ct)
    {
        var messages = BuildMessages(goal, skills, tools, strict);
        var settings = _config.Settings?.Clone()
            ?? GenerateSettings.With(temperature: _config.Temperature, maxTokens: _config.MaxTokens, topP: 0.95, topK: 20, minTokens: 8, repetitionPenalty: 1.05);
        settings.ResponseFormat = strict
            ? ResponseFormat.CreateJsonSchema(PlanSchema.Name, PlanSchema.Build(tools.ToolNames))
            : ResponseFormat.CreateJsonObject();

        ChatCompletionsResponse response;
        try
        {
            response = await _llm.SendFullAsync(messages, settings, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (strict && ex is not OperationCanceledException)
        {
            Log.Warning(ex, "PlanGenerator: запрос со строгой схемой не прошёл");
            return [];
        }

        usage.AddLlmUsage(response?.Usage);

        var content = response?.Choices is { Count: > 0 }
            ? response.Choices[0].Message?.Content?.ToString()
            : null;

        if (string.IsNullOrWhiteSpace(content))
        {
            Log.Warning("PlanGenerator: LLM вернул пустой ответ");
            return [];
        }

        var steps = ParseSteps(content);

        if (steps.Count == 0)
            Log.Warning("PlanGenerator: не удалось распарсить шаги из ответа LLM");

        return steps;
    }

    #region Промпт

    /// <summary>
    /// Сообщения плана по зонам: правила, порты и образец ответа одинаковы от хода к ходу и стоят первыми под меткой
    /// кэша провайдера; перечень инструментов под задачу меняется от хода к ходу и идет вторым; задача последней.
    /// </summary>
    private List<LLMMessage> BuildMessages(string goal, List<Skill> skills, ToolRegistry tools, bool strict)
    {
        var messages = new List<LLMMessage>
        {
            new(LLMMessage.SystemRole, new MessageContent { new TextContentItem(BuildRules(strict)) { CacheControl = CacheControl.Ephemeral } }),
        };
        if (BuildCatalog(skills, tools) is { } catalog)
            messages.Add(LLMMessage.CreateMessage(Roles.System, catalog));
        messages.Add(LLMMessage.CreateMessage(Roles.User, goal));
        return messages;
    }

    /// <summary>Карта «порт → значение» в форме, которую ждёт схема: словарь либо массив пар.</summary>
    private static string Map(bool strict, string key, string value) =>
        strict ? $"[{{\"key\": \"{key}\", \"value\": \"{value}\"}}]" : $"{{\"{key}\": \"{value}\"}}";

    /// <summary>
    /// Правила плана из файла <c>Resources/Prompts/plan-rules.md</c>: от строгой схемы зависят форма карт портов и пустого
    /// инструмента, от настроек потолок шагов и справочник портов.
    /// </summary>
    private string BuildRules(bool strict)
    {
        var noArgs = strict ? "[]" : "{}";
        var ports = string.IsNullOrWhiteSpace(_config.PortsPrompt)
            ? ""
            : "\n### Порты инструментов и правила соединения\n" + _config.PortsPrompt.Trim() + "\n";
        return PromptFiles.Format("plan-rules",
            ("max_steps", _config.MaxSteps.ToString()),
            ("tool_empty", strict ? "оставь tool пустой строкой \"\"" : "оставь tool = null"),
            ("outputs_map", Map(strict, "имя_порта_инструмента", "идентификатор_артефакта")),
            ("input_map", Map(strict, "имя_порта_инструмента", "источник")),
            ("ports", ports),
            ("no_args", noArgs),
            ("essay_outputs", Map(strict, "essay", "artifact_essay_1")),
            ("task_input", Map(strict, "task", "user_context.message")),
            ("content_input", Map(strict, "content", "step_0.outputs.essay")));
    }

    /// <summary>Перечень инструментов и навыков под эту задачу; <c>null</c>, перечислять нечего.</summary>
    private static string? BuildCatalog(List<Skill> skills, ToolRegistry tools)
    {
        var sb = new StringBuilder();

        if (tools is { Count: > 0 })
        {
            sb.AppendLine("### Доступные инструменты");
            foreach (var def in tools.GetDefinitions())
            {
                sb.AppendLine($"- **{def.Function.Name}**: {def.Function.Description}");

                // Пустую схему не печатаем. «Параметры: {}» — не сведение, а приглашение
                // придумать аргументы: модель заполняет args тем, что и так придёт портом.
                if (DeclaresParameters(def.Function.Parameters))
                    sb.AppendLine($"  Параметры: {def.Function.Parameters!.Value}");
            }
        }

        if (skills.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("### Доступные навыки (инструкции)");
            foreach (var skill in skills)
                sb.AppendLine($"- **{skill.Name}**: {skill.Description}");
        }

        return sb.Length > 0 ? sb.ToString() : null;
    }

    /// <summary>
    /// Объявляет ли схема хотя бы один параметр.
    /// </summary>
    /// <remarks>
    /// Инструмент без параметров — обычное дело там, где данные ходят портами
    /// (<see cref="PlanStep.InputMapping"/>), а не аргументами вызова. Печатать ему
    /// «Параметры: {"type":"object","properties":{}}» значит занимать место в промпте строкой,
    /// которая ничего не сообщает, и наводить модель на мысль, что аргументы всё-таки нужны.
    /// </remarks>
    private static bool DeclaresParameters(JsonElement? schema)
    {
        if (schema is not { ValueKind: JsonValueKind.Object } value) return false;

        return value.TryGetProperty("properties", out var properties)
               && properties.ValueKind == JsonValueKind.Object
               && properties.EnumerateObject().Any();
    }

    #endregion

    #region Парсинг

    private static List<PlanStep> ParseSteps(string json)
    {
        try
        {
            json = ExtractJsonBlock(json);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("steps", out var stepsEl) || stepsEl.ValueKind != JsonValueKind.Array)
                return [];

            var steps = new List<PlanStep>();
            foreach (var el in stepsEl.EnumerateArray())
            {
                // id/description могут быть null или не-строкой — тогда используем fallback,
                // иначе null Id уронит построение ярусов (ArgumentNullException в словаре)
                var id = el.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString() : null;
                var description = el.TryGetProperty("description", out var descEl) && descEl.ValueKind == JsonValueKind.String
                    ? descEl.GetString() : null;

                var doneWhen = el.TryGetProperty("done_when", out var doneEl) && doneEl.ValueKind == JsonValueKind.String
                    ? doneEl.GetString() : null;

                // Пустая строка в tool — «инструмента нет» строгой схемы (см. PlanSchema.NoTool).
                var tool = el.TryGetProperty("tool", out var toolEl) && toolEl.ValueKind == JsonValueKind.String
                    ? toolEl.GetString() : null;

                var step = new PlanStep
                {
                    Id = !string.IsNullOrWhiteSpace(id) ? id : $"step_{steps.Count}",
                    Description = !string.IsNullOrWhiteSpace(description) ? description : "",
                    DoneWhen = doneWhen?.Trim() ?? "",
                    ToolName = string.IsNullOrWhiteSpace(tool) ? null : tool,
                };

                if (el.TryGetProperty("args", out var argsEl) && argsEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in argsEl.EnumerateObject())
                        step.ToolArguments[prop.Name] = prop.Value.ToString();
                }
                else if (argsEl.ValueKind == JsonValueKind.Array)
                {
                    ReadPairs(argsEl, "args", step.ToolArguments);
                }

                ReadStringMap(el, "outputs", step.Outputs);
                ReadStringMap(el, "input_mapping", step.InputMapping);

                if (el.TryGetProperty("depends_on", out var depsEl) && depsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var dep in depsEl.EnumerateArray())
                    {
                        // Не-строковый элемент (число/объект) пропускаем,
                        // иначе GetString() выбросит исключение и весь план будет потерян
                        if (dep.ValueKind != JsonValueKind.String)
                        {
                            Log.Warning("PlanGenerator: элемент depends_on имеет тип {Kind}, пропущен", dep.ValueKind);
                            continue;
                        }

                        var depId = dep.GetString();
                        if (!string.IsNullOrEmpty(depId))
                            step.DependsOn.Add(depId);
                    }
                }

                steps.Add(step);
            }

            return steps;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "PlanGenerator: ошибка парсинга JSON плана");
            return [];
        }
    }

    /// <summary>
    /// Читает объект вида {"порт": "значение"} в словарь, пропуская не-строковые значения.
    /// </summary>
    /// <remarks>
    /// Модель регулярно кладёт в такие карты объекты и числа. GetString() на них бросает
    /// исключение, а оно в ParseSteps означает потерю ВСЕГО плана — поэтому пропускаем
    /// поэлементно и с предупреждением.
    /// </remarks>
    private static void ReadStringMap(JsonElement element, string propertyName, Dictionary<string, string> target)
    {
        if (!element.TryGetProperty(propertyName, out var mapEl))
            return;

        // Строгая схема отдаёт карту массивом пар (см. PlanSchema): словарей с произвольными
        // ключами строгий режим не допускает.
        if (mapEl.ValueKind == JsonValueKind.Array)
        {
            ReadPairs(mapEl, propertyName, target);
            return;
        }

        if (mapEl.ValueKind != JsonValueKind.Object)
            return;

        foreach (var prop in mapEl.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.String)
            {
                Log.Warning("PlanGenerator: {Property}.{Key} имеет тип {Kind}, пропущен",
                    propertyName, prop.Name, prop.Value.ValueKind);
                continue;
            }

            var value = prop.Value.GetString();
            if (!string.IsNullOrWhiteSpace(value))
                target[prop.Name] = value;
        }
    }

    /// <summary>Читает массив пар <c>{"key", "value"}</c> в словарь; пара без строк пропускается.</summary>
    private static void ReadPairs(JsonElement pairs, string propertyName, Dictionary<string, string> target)
    {
        foreach (var pair in pairs.EnumerateArray())
        {
            if (pair.ValueKind != JsonValueKind.Object
                || !pair.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String
                || !pair.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String)
            {
                Log.Warning("PlanGenerator: элемент {Property} не пара key/value, пропущен", propertyName);
                continue;
            }

            var name = key.GetString();
            var text = value.GetString();
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(text))
                target[name] = text;
        }
    }

    /// <summary>Извлекает JSON из markdown code fence если нужно.</summary>
    private static string ExtractJsonBlock(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start >= 0 && end > start)
            return text[start..(end + 1)];
        return text;
    }

    #endregion

    #region Ярусная декомпозиция (алгоритм Кана)

    /// <summary>
    /// Строит DAG из шагов, выполняет <see cref="TopologicalSort"/> (Кан),
    /// и разбивает на ярусы по глубине зависимостей.
    /// </summary>
    private static (List<PlanTier> Tiers, bool HasCycle) BuildTiers(List<PlanStep> steps)
    {
        var indexById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < steps.Count; i++)
            indexById[steps[i].Id] = i;

        var graph = new Graph(steps.Count);
        foreach (var step in steps)
        {
            if (!indexById.TryGetValue(step.Id, out var toIdx)) continue;
            foreach (var dep in step.DependsOn)
            {
                if (indexById.TryGetValue(dep, out var fromIdx))
                    graph.AddArc(fromIdx, toIdx);
            }
        }

        var topo = new TopologicalSort(graph);
        if (topo.HasCycle)
        {
            Log.Warning("PlanGenerator: обнаружен цикл в зависимостях плана");
            return ([], true);
        }

        // Вычисляем ярус каждой вершины: level[v] = max(level[dep] + 1)
        var level = new int[steps.Count];
        foreach (var v in topo.Order)
        {
            foreach (var u in graph.Adj(v))
                level[u] = Math.Max(level[u], level[v] + 1);
        }

        // Проставляем ярус в шаги и группируем
        for (int i = 0; i < steps.Count; i++)
            steps[i].Tier = level[i];

        var tiers = level
            .Select((lvl, idx) => (lvl, step: steps[idx]))
            .GroupBy(x => x.lvl)
            .OrderBy(g => g.Key)
            .Select(g => new PlanTier(g.Key, g.Select(x => x.step).ToList()))
            .ToList();

        return (tiers, false);
    }

    #endregion

    private List<Skill> CombineSkills(IReadOnlyList<Skill> additional)
    {
        if (additional is not { Count: > 0 }) return _skills;
        var combined = new List<Skill>(_skills);
        combined.AddRange(additional);
        return combined;
    }
}

/// <summary>Конфигурация генератора планов.</summary>
public sealed class PlanGeneratorConfig
{
    /// <summary>Максимальное количество шагов в плане.</summary>
    public int MaxSteps { get; set; } = 20;

    /// <summary>Температура генерации (0..2). Низкая — более детерминированный план.</summary>
    public double Temperature { get; set; } = 0.2;

    /// <summary>Максимальное число токенов в ответе LLM.</summary>
    public int? MaxTokens { get; set; } = 4096;

    /// <summary>
    /// Строгая схема ответа (<see cref="PlanSchema"/>): перечень инструментов закрыт на декодере.
    /// Выключено по умолчанию: провайдер без поддержки схем получает свободный JSON сразу, а с
    /// включённой схемой — вторым запросом, если первый не дал плана.
    /// </summary>
    public bool StrictSchema { get; set; }

    /// <summary>
    /// Справочник портов инструментов и правила их соединения — вставляется в системный промпт
    /// отдельной секцией. <c>null</c>/пусто — секции нет, план строится без маппинга данных.
    /// </summary>
    /// <remarks>
    /// Текст задаёт ПРИЛОЖЕНИЕ, а не библиотека: онтология данных (сложный тип, семантика,
    /// область знаний) принадлежит конкретной системе агентов, и зашивать её сюда значило бы
    /// навязать её всем потребителям. Библиотека отвечает лишь за то, чтобы справочник дошёл
    /// до модели, а маппинг вернулся распарсенным (<see cref="PlanStep.InputMapping"/>).
    /// </remarks>
    public string PortsPrompt { get; set; }

    /// <summary>
    /// Начальные настройки запроса плана; <c>null</c> — прежние: <see cref="Temperature"/> и <see cref="MaxTokens"/>
    /// поверх умолчаний конструктора <see cref="GenerateSettings"/>.
    /// </summary>
    /// <remarks>
    /// Заданные настройки берутся как есть (копией), <see cref="Temperature"/> и <see cref="MaxTokens"/> тогда не
    /// применяются: так вызывающий, который ничего не задаёт (<see cref="GenerateSettings.ProviderDefaults"/>),
    /// получает умолчания провайдера, а не зашитые здесь значения.
    /// </remarks>
    public GenerateSettings Settings { get; set; }
}
