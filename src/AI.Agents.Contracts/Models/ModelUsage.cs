namespace AI.Agents.Contracts.Models;

/// <summary>
/// Расход на модель: токены и деньги.
/// </summary>
/// <remarks>
/// Деньги — в той единице, в которой считает реализация <see cref="IModelPort"/>; в пределах одного запуска
/// единица одна. Плательщик в контракте не виден: учет ведет реализация порта.
/// </remarks>
public sealed record ModelUsage
{
    /// <summary>Токены запроса, включая взятые из кэша.</summary>
    public required long InputTokens { get; init; }

    /// <summary>Токены ответа, включая рассуждение.</summary>
    public required long OutputTokens { get; init; }

    /// <summary>
    /// Часть <see cref="InputTokens"/>, которую провайдер взял из кэша запроса (обычно дешевле);
    /// <see langword="null"/>: провайдер не сообщил.
    /// </summary>
    public long? CachedInputTokens { get; init; }

    /// <summary>Часть <see cref="OutputTokens"/>, ушедшая на рассуждение; <see langword="null"/>: провайдер не сообщил.</summary>
    public long? ReasoningTokens { get; init; }

    /// <summary>Стоимость; <see langword="null"/>: провайдер ее не сообщил.</summary>
    public decimal? Cost { get; init; }

    /// <summary>
    /// Сумма расхода двух вызовов (попыток, шагов) — единственное правило сложения расхода.
    /// </summary>
    /// <param name="total">Накопленный расход; <see langword="null"/> — расхода еще не было.</param>
    /// <param name="add">Расход очередного вызова; <see langword="null"/> — провайдер его не сообщил.</param>
    /// <returns>
    /// Сумма; <see langword="null"/>, если оба <see langword="null"/>. Необязательное поле (стоимость, кэш,
    /// рассуждение) <see langword="null"/>, только если его не сообщил ни один из двух: неизвестную часть суммы
    /// не выдумываем, но и известную не теряем.
    /// </returns>
    public static ModelUsage? Sum(ModelUsage? total, ModelUsage? add) =>
        add == null ? total
        : total == null ? add
        : new ModelUsage
        {
            InputTokens = total.InputTokens + add.InputTokens,
            OutputTokens = total.OutputTokens + add.OutputTokens,
            CachedInputTokens = Plus(total.CachedInputTokens, add.CachedInputTokens),
            ReasoningTokens = Plus(total.ReasoningTokens, add.ReasoningTokens),
            Cost = total.Cost == null && add.Cost == null ? null : (total.Cost ?? 0) + (add.Cost ?? 0),
        };

    private static long? Plus(long? a, long? b) => a == null && b == null ? null : (a ?? 0) + (b ?? 0);
}
