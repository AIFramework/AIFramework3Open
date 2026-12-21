namespace AI.Agents.Contracts.Models.Routing;

/// <summary>Ячейка матрицы: одна модель у одного провайдера со своей ценой и условиями допуска.</summary>
/// <remarks>
/// Открытого конструктора нет: ячейку создает только <see cref="ModelMatrix.Load"/> после проверки. Поэтому
/// политика порядка не может ни придумать ячейку, ни поменять ее условия: это гарантирует тип, а не договоренность.
/// Ячейки сравниваются по ссылке.
/// </remarks>
public sealed class ModelCell
{
    internal ModelCell(
        string modelId, string provider, string providerModel, CellPrice? price, int contextWindow, int maxOutputTokens,
        bool supportsTools, bool enabled, CellAdmission admission, CellCooldown cooldown, IReadOnlyList<string> modes, bool outbound,
        SchemaDelivery schemaDelivery)
    {
        SchemaDelivery = schemaDelivery;
        ModelId = modelId;
        Provider = provider;
        ProviderModel = providerModel;
        Price = price;
        ContextWindow = contextWindow;
        MaxOutputTokens = maxOutputTokens;
        SupportsTools = supportsTools;
        Enabled = enabled;
        Admission = admission;
        Cooldown = cooldown;
        Modes = modes;
        Outbound = outbound;
        Name = modelId + "@" + provider;
    }

    /// <summary>Имя ячейки, уникальное в матрице: <c>модель@провайдер</c>.</summary>
    public string Name { get; }

    /// <summary>Идентификатор модели: строка матрицы. Определяется только в разделе AIF.</summary>
    public string ModelId { get; }

    /// <summary>Ключ провайдера; по нему продукт выбирает клиент и пул ключей.</summary>
    public string Provider { get; }

    /// <summary>Имя модели у провайдера: с ним сверяется поле <c>model</c> ответа (подмена модели).</summary>
    public string ProviderModel { get; }

    /// <summary>
    /// Цены за 1 млн токенов; <see langword="null"/>: цена не задана, стоимость вызова — та, что сообщил порт.
    /// </summary>
    public CellPrice? Price { get; }

    /// <summary>Окно контекста, токены.</summary>
    public int ContextWindow { get; }

    /// <summary>Предел ответа, токены.</summary>
    public int MaxOutputTokens { get; }

    /// <summary>
    /// Провайдер принимает вызов инструментов. Это свойство ячейки; нужны ли инструменты, маршрутизатор берет из
    /// запроса (в нем есть инструменты).
    /// </summary>
    public bool SupportsTools { get; }

    /// <summary>
    /// Как модель ячейки выдает ответ по схеме (поле книги <c>schemaDelivery</c>); нет поля —
    /// <see cref="Models.SchemaDelivery.NativeSchema"/>. Провайдер отверг схему в родном режиме — меняйте это поле.
    /// </summary>
    public SchemaDelivery SchemaDelivery { get; }

    /// <summary>Ячейка включена; выключенная проверяется при загрузке, но в вызовы не идет.</summary>
    public bool Enabled { get; }

    /// <summary>Условия допуска: их проверяет маршрутизатор до политики порядка.</summary>
    public CellAdmission Admission { get; }

    /// <summary>Выключение: N сбоев подряд — выключить на срок T, вернуть после пробного вызова.</summary>
    public CellCooldown Cooldown { get; }

    /// <summary>
    /// Режимы, в которых ячейка допустима: режимы ее провайдера, суженные полем <c>modes</c> ячейки. У матрицы
    /// схемы 1 — один <see cref="ModelMatrix.DefaultMode"/>.
    /// </summary>
    public IReadOnlyList<string> Modes { get; }

    /// <summary>Провайдер ячейки выводит данные наружу (<see cref="MatrixProvider.Outbound"/>).</summary>
    public bool Outbound { get; }

    /// <summary>Допустима ли ячейка в режиме.</summary>
    /// <param name="mode">Имя режима.</param>
    public bool AllowedIn(string mode) => Modes.Contains(mode, StringComparer.Ordinal);

    /// <summary>Стоимость вызова по цене ячейки.</summary>
    /// <param name="usage">Расход вызова; <see langword="null"/>: провайдер его не сообщил.</param>
    /// <returns>
    /// Токены × цена в валюте ячейки; без цены ячейки — стоимость, которую сообщил порт; <see langword="null"/>,
    /// если ее не узнать.
    /// </returns>
    public decimal? CostOf(ModelUsage? usage) =>
        usage == null ? null
        : Price == null ? usage.Cost
        : Price.Cost(usage.InputTokens - (usage.CachedInputTokens ?? 0), usage.CachedInputTokens ?? 0, usage.OutputTokens);

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>Цены ячейки за 1 млн токенов.</summary>
public sealed record CellPrice
{
    /// <summary>Вход без кеша.</summary>
    public required decimal InputPer1M { get; init; }

    /// <summary>Вход из кеша запроса.</summary>
    public required decimal CachedInputPer1M { get; init; }

    /// <summary>Выход, включая рассуждение.</summary>
    public required decimal OutputPer1M { get; init; }

    /// <summary>Валюта как данные (ISO 4217); пересчета нет, цены разных валют не складываются.</summary>
    public required string Currency { get; init; }

    /// <summary>Стоимость вызова — единственная формула цены ячейки.</summary>
    /// <param name="uncachedInputTokens">Вход без кеша, токены.</param>
    /// <param name="cachedInputTokens">Вход из кеша, токены.</param>
    /// <param name="outputTokens">Выход, токены.</param>
    /// <returns>Стоимость в <see cref="Currency"/>.</returns>
    public decimal Cost(long uncachedInputTokens, long cachedInputTokens, long outputTokens) =>
        (uncachedInputTokens * InputPer1M + cachedInputTokens * CachedInputPer1M + outputTokens * OutputPer1M) / 1_000_000m;
}

/// <summary>Условия допуска ячейки к вызову.</summary>
public sealed record CellAdmission
{
    /// <summary>Предел стоимости одного вызова в валюте ячейки; <see langword="null"/>: без предела.</summary>
    public decimal? MaxCostPerCall { get; init; }

    /// <summary>Роли, для которых ячейка допустима; пусто — любые.</summary>
    public required IReadOnlyList<string> Roles { get; init; }

    /// <summary>Виды задач (<see cref="ModelAsk.TaskKind"/>); пусто — любые.</summary>
    public required IReadOnlyList<string> TaskKinds { get; init; }

    /// <summary>Допустима ли ячейка для роли и вида задачи.</summary>
    /// <param name="role">Роль вызова.</param>
    /// <param name="taskKind">Вид задачи; <see langword="null"/> — не задан (подходит любой ячейке).</param>
    public bool Admits(string role, string? taskKind) =>
        (Roles.Count == 0 || Roles.Contains(role, StringComparer.Ordinal))
        && (TaskKinds.Count == 0 || taskKind == null || TaskKinds.Contains(taskKind, StringComparer.Ordinal));
}

/// <summary>Правило выключения ячейки.</summary>
public sealed record CellCooldown
{
    /// <summary>N — сбоев подряд до выключения, не меньше 1.</summary>
    public required int FailuresBeforeCooldown { get; init; }

    /// <summary>T — срок выключения, больше нуля.</summary>
    public required TimeSpan Cooldown { get; init; }
}
