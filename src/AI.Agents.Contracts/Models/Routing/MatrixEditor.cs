using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AI.Agents.Contracts.Models.Routing;

/// <summary>
/// Операции над матрицей для редактора и консольной команды: показать ячейки с условиями и замерами, включить или
/// выключить ячейку. Та же схема и тот же валидатор, что у <see cref="ModelMatrix.Load"/>: второй схемы нет.
/// </summary>
public static class MatrixEditor
{
    /// <summary>Ячейки с ценами, окнами и условиями — таблицей для человека.</summary>
    /// <param name="matrix">Матрица.</param>
    public static string Table(ModelMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        var text = new StringBuilder();
        foreach (ModelCell cell in matrix.Cells)
        {
            text.Append(cell.Enabled ? "  " : "- ").Append(cell.Name).Append(" → ").Append(cell.ProviderModel).AppendLine();
            text.Append("    цена: ").Append(cell.Price is { } p
                ? string.Create(CultureInfo.InvariantCulture, $"вход {p.InputPer1M}, кеш {p.CachedInputPer1M}, выход {p.OutputPer1M} {p.Currency} за 1М")
                : "не задана (стоимость сообщает порт)").AppendLine();
            text.Append(CultureInfo.InvariantCulture, $"    окно {cell.ContextWindow}, ответ до {cell.MaxOutputTokens}, инструменты: {(cell.SupportsTools ? "да" : "нет")}").AppendLine();
            text.Append("    допуск: ").Append(Admission(cell.Admission)).AppendLine();
            text.Append(CultureInfo.InvariantCulture, $"    выключение: {cell.Cooldown.FailuresBeforeCooldown} сбоев подряд → {cell.Cooldown.Cooldown.TotalSeconds} с, затем проба").AppendLine();
        }

        bool modes = matrix.SchemaVersion >= 2;
        if (modes)
        {
            foreach (MatrixMode mode in matrix.Modes)
                text.Append("режим ").Append(mode.Name).Append(mode.OutboundAllowed ? ": выход наружу разрешен" : ": без выхода наружу").AppendLine();
            foreach (MatrixProvider provider in matrix.Providers)
                text.Append("провайдер ").Append(provider.Name).Append(provider.Outbound ? " (наружу)" : " (свой контур)")
                    .Append(": ").AppendJoin(", ", provider.Modes).AppendLine();
        }

        foreach (string role in matrix.Roles)
            foreach (MatrixMode mode in matrix.Modes)
            {
                IReadOnlyList<string> chain = matrix.ChainOf(new ModelRole(role), mode.Name);
                text.Append("цепочка ").Append(role).Append(modes ? " [" + mode.Name + "]" : "").Append(": ");
                (chain.Count == 0 ? text.Append("роль недоступна") : text.AppendJoin(" → ", chain)).AppendLine();
            }
        foreach (MatrixIssue warning in matrix.Warnings)
            text.Append("предупреждение ").Append(warning).AppendLine();
        return text.ToString();
    }

    /// <summary>Замеры ячеек в корзине длины контекста — таблицей для человека.</summary>
    /// <param name="matrix">Матрица.</param>
    /// <param name="measurements">Замеры.</param>
    /// <param name="contextTokens">Длина контекста, для которой показать корзину.</param>
    /// <param name="cancellationToken">Отмена.</param>
    public static async ValueTask<string> MeasurementsAsync(
        ModelMatrix matrix, ICellMeasurements measurements, long contextTokens, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(measurements);
        var text = new StringBuilder();
        foreach (ModelCell cell in matrix.Cells)
        {
            CellStats? stats = await measurements.StatsAsync(cell, contextTokens, cancellationToken).ConfigureAwait(false);
            text.Append(cell.Name).Append(": ").Append(stats == null
                ? "замеров мало"
                : string.Create(CultureInfo.InvariantCulture,
                    $"{stats.Calls} вызовов, сбоев {stats.FailureRate:P0}, первый токен {Ms(stats.TimeToFirstToken)}, " +
                    $"{(stats.TokensPerSecond is { } s ? s.ToString("F1", CultureInfo.InvariantCulture) + " ток/с" : "скорость —")}, " +
                    $"средняя стоимость {(stats.MeanCost is { } c ? c.ToString("0.######", CultureInfo.InvariantCulture) + " " + cell.Price!.Currency : "—")}"))
                .AppendLine();
        }

        return text.ToString();
    }

    /// <summary>Итог проверки — построчно: сначала ошибки, затем предупреждения.</summary>
    /// <param name="validation">Итог <see cref="ModelMatrix.Validate"/>.</param>
    public static string Report(MatrixValidation validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var text = new StringBuilder(validation.IsValid ? "Матрица в порядке." : $"Ошибок: {validation.Errors.Count}.").AppendLine();
        foreach (MatrixIssue error in validation.Errors)
            text.Append("ошибка ").Append(error).AppendLine();
        foreach (MatrixIssue warning in validation.Warnings)
            text.Append("предупреждение ").Append(warning).AppendLine();
        return text.ToString();
    }

    /// <summary>Включить или выключить ячейку в тексте файла продукта.</summary>
    /// <param name="json">Текст файла продукта.</param>
    /// <param name="cellName">Имя ячейки <c>модель@провайдер</c>.</param>
    /// <param name="enabled">Включить.</param>
    /// <returns>Новый текст файла (с отступами; остальные разделы сохраняются как есть).</returns>
    /// <exception cref="InvalidDataException">Исходный текст или итог не проходит проверку — например, выключена последняя допустимая ячейка роли.</exception>
    /// <exception cref="ArgumentException">Ячейки нет в матрице.</exception>
    public static string SetEnabled(string json, string cellName, bool enabled)
    {
        ModelCell cell = ModelMatrix.Load(json).Cell(cellName);
        JsonNode root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
        JsonArray cells = root["aif"]!["models"]![cell.ModelId]!["cells"]!.AsArray();
        JsonObject target = cells.OfType<JsonObject>().Single(c => (string?)c["provider"] == cell.Provider);
        if (enabled)
            target.Remove("enabled");
        else
            target["enabled"] = false;

        string result = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        ModelMatrix.Load(result);
        return result;
    }

    private static string Admission(CellAdmission admission) =>
        string.Join("; ",
            admission.MaxCostPerCall is { } limit ? "предел " + limit.ToString(CultureInfo.InvariantCulture) + " за вызов" : "без предела цены",
            admission.LegacyRoles.Count == 0 ? "любые роли" : "роли " + string.Join(", ", admission.LegacyRoles),
            admission.LegacyTaskKinds.Count == 0 ? "любые задачи" : "задачи " + string.Join(", ", admission.LegacyTaskKinds));

    private static string Ms(TimeSpan? time) => time is { } t ? ((int)t.TotalMilliseconds).ToString(CultureInfo.InvariantCulture) + " мс" : "—";
}
