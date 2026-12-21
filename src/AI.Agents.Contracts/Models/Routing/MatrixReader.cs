using System.Text.Json;

namespace AI.Agents.Contracts.Models.Routing;

/// <summary>
/// Разбор и проверка раздела <c>aif</c>: копит все ошибки и предупреждения. Схема 1 читается как схема 2 с одним
/// режимом <see cref="ModelMatrix.DefaultMode"/>: дальше загрузки разницы между ними нет.
/// </summary>
internal sealed partial class MatrixReader
{
    private static readonly string[] SectionFieldsV1 = ["schemaVersion", "models", "chains"];
    private static readonly string[] SectionFieldsV2 = ["schemaVersion", "modes", "providers", "models", "chains", "taskKinds", "taskChains"];
    private static readonly string[] ModeFields = ["outboundAllowed"];
    private static readonly string[] ProviderFields = ["outbound", "modes"];
    private static readonly string[] ModelFields = ["cells", "publicName", "publicId"];
    private static readonly string[] CellFieldsV1 =
        ["provider", "providerModel", "price", "contextWindow", "maxOutputTokens", "supportsTools", "enabled", "admission", "cooldown"];
    private static readonly string[] CellFieldsV2 = [.. CellFieldsV1, "modes", "schemaDelivery"];
    private static readonly string[] PriceFields = ["input", "cachedInput", "output", "currency"];
    private static readonly string[] AdmissionFields = ["maxCostPerCall", "roles", "taskKinds"];
    private static readonly string[] CooldownFields = ["failures", "seconds"];
    internal static readonly MatrixMode WorkMode = new() { Name = ModelMatrix.DefaultMode, OutboundAllowed = true };

    private readonly List<MatrixIssue> _errors = [];
    private readonly List<MatrixIssue> _warnings = [];
    private readonly HashSet<string> _brokenModels = new(StringComparer.Ordinal);
    private readonly List<MatrixMode> _modes = [];
    private readonly Dictionary<string, MatrixProvider> _providers = new(StringComparer.Ordinal);
    private bool _v1;

    public void Error(MatrixIssueKind kind, string path, string message) => _errors.Add(new MatrixIssue { Kind = kind, Path = path, Message = message });

    public MatrixValidation Result() => new() { Errors = _errors, Warnings = _warnings };

    public ModelMatrix? Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("aif", out JsonElement aif) || aif.ValueKind != JsonValueKind.Object)
        {
            Error(MatrixIssueKind.Missing, "$.aif", "Нет раздела aif.");
            return null;
        }

        const string at = "$.aif";
        int version = Int(aif, at, "schemaVersion") ?? 0;
        if (version is not (1 or ModelMatrix.CurrentSchemaVersion) && Has(aif, "schemaVersion"))
            Error(MatrixIssueKind.SchemaVersion, at + ".schemaVersion", $"Версия схемы {version} не поддерживается; поддерживаются 1 и {ModelMatrix.CurrentSchemaVersion}.");

        _v1 = version == 1;
        Fields(aif, at, _v1 ? SectionFieldsV1 : SectionFieldsV2);
        if (_v1)
            _modes.Add(WorkMode);
        else
        {
            ReadModes(aif, at);
            ReadProviders(aif, at);
        }

        List<ModelCell> cells = ReadModels(aif, at);
        IReadOnlyList<MatrixProvider> providers = _v1
            ? [.. cells.Select(c => c.Provider).Distinct(StringComparer.Ordinal).Select(p => new MatrixProvider { Name = p, Outbound = true, Modes = [ModelMatrix.DefaultMode] })]
            : [.. _providers.Values];
        MatrixChains chains = new MatrixChainReader(this, _v1, _modes, _brokenModels, cells).Read(aif, at);
        CheckCurrencies(cells, at);
        return new ModelMatrix(version, cells, _modes, providers, chains, _warnings);
    }

    private void ReadModes(JsonElement aif, string at)
    {
        if (!Object(aif, at, "modes", out JsonElement modes))
            return;
        if (!modes.EnumerateObject().Any())
            Error(MatrixIssueKind.Missing, at + ".modes", "Не задано ни одного режима.");

        foreach (JsonProperty mode in modes.EnumerateObject())
        {
            string modeAt = $"{at}.modes.{mode.Name}";
            if (!Named(mode, modeAt, "режима"))
                continue;
            Fields(mode.Value, modeAt, ModeFields);
            if (RequiredBool(mode.Value, modeAt, "outboundAllowed") is { } allowed)
                _modes.Add(new MatrixMode { Name = mode.Name, OutboundAllowed = allowed });
        }
    }

    private void ReadProviders(JsonElement aif, string at)
    {
        if (!Object(aif, at, "providers", out JsonElement providers))
            return;
        if (!providers.EnumerateObject().Any())
            Error(MatrixIssueKind.Missing, at + ".providers", "Не задано ни одного провайдера.");

        foreach (JsonProperty provider in providers.EnumerateObject())
        {
            string providerAt = $"{at}.providers.{provider.Name}";
            if (!Named(provider, providerAt, "провайдера"))
                continue;
            Fields(provider.Value, providerAt, ProviderFields);
            bool? outbound = RequiredBool(provider.Value, providerAt, "outbound");
            string[]? modes = ModeList(provider.Value, providerAt, allowed: null);
            if (outbound == null || modes == null)
                continue;

            foreach (string closed in modes.Where(m => outbound.Value && _modes.Any(x => x.Name == m && !x.OutboundAllowed)))
                Error(MatrixIssueKind.OutboundInClosedMode, providerAt + ".modes",
                    $"Провайдер {provider.Name} выводит данные наружу, а в режиме {closed} выход наружу запрещен.");
            _providers[provider.Name] = new MatrixProvider { Name = provider.Name, Outbound = outbound.Value, Modes = modes };
        }
    }

    /// <summary>Список режимов: непустой, только известные, при <paramref name="allowed"/> — не шире его.</summary>
    private string[]? ModeList(JsonElement obj, string at, IReadOnlyList<string>? allowed)
    {
        if (!Array(obj, at, "modes", out _))
            return null;
        int before = _errors.Count;
        string[] modes = Strings(obj, at, "modes");
        if (_errors.Count > before)
            return null;
        if (modes.Length == 0)
            Error(MatrixIssueKind.Missing, at + ".modes", "Список режимов пуст: допуск ни в один режим.");
        foreach (string mode in modes)
            if (_modes.All(m => m.Name != mode))
                Error(MatrixIssueKind.UnknownMode, at + ".modes", $"Режима {mode} нет в разделе modes.");
            else if (allowed != null && !allowed.Contains(mode, StringComparer.Ordinal))
                Error(MatrixIssueKind.Contradiction, at + ".modes",
                    $"Режим {mode} не разрешен провайдеру: ячейка может сузить режимы провайдера, но не расширить.");
        return _errors.Count > before ? null : modes;
    }

    private List<ModelCell> ReadModels(JsonElement aif, string at)
    {
        var cells = new List<ModelCell>();
        if (!Object(aif, at, "models", out JsonElement models))
            return cells;
        if (!models.EnumerateObject().Any())
            Error(MatrixIssueKind.Missing, at + ".models", "В матрице нет ни одной модели.");

        foreach (JsonProperty model in models.EnumerateObject())
        {
            string modelAt = $"{at}.models.{model.Name}";
            if (!Named(model, modelAt, "модели"))
                continue;

            Fields(model.Value, modelAt, ModelFields);
            var shown = new ShownModel
            {
                Id = (Has(model.Value, "publicId") ? Text(model.Value, modelAt, "publicId") : null) ?? model.Name,
                Name = (Has(model.Value, "publicName") ? Text(model.Value, modelAt, "publicName") : null) ?? model.Name,
            };
            if (!Array(model.Value, modelAt, "cells", out JsonElement list))
                continue;
            if (list.GetArrayLength() == 0)
                Error(MatrixIssueKind.Missing, modelAt + ".cells", "У модели нет ни одной ячейки.");

            int index = 0;
            foreach (JsonElement cell in list.EnumerateArray())
            {
                string cellAt = $"{modelAt}.cells[{index++}]";
                ModelCell? read = ReadCell(model.Name, shown, cell, cellAt);
                if (read == null)
                    _brokenModels.Add(model.Name);
                else if (cells.Any(c => c.Name == read.Name))
                    Error(MatrixIssueKind.Contradiction, cellAt + ".provider", $"Ячейка {read.Name} задана дважды.");
                else
                    cells.Add(read);
            }
        }

        return cells;
    }

    private ModelCell? ReadCell(string modelId, ShownModel shown, JsonElement cell, string at)
    {
        if (cell.ValueKind != JsonValueKind.Object)
        {
            Error(MatrixIssueKind.Missing, at, "Ячейка должна быть объектом.");
            return null;
        }

        int before = _errors.Count;
        Fields(cell, at, _v1 ? CellFieldsV1 : CellFieldsV2);
        string? provider = Text(cell, at, "provider");
        string? providerModel = Text(cell, at, "providerModel");
        CellPrice? price = ReadPrice(cell, at);
        int? window = Int(cell, at, "contextWindow");
        int? maxOutput = Int(cell, at, "maxOutputTokens");
        if (window is <= 0)
            Error(MatrixIssueKind.Contradiction, at + ".contextWindow", "Окно контекста должно быть больше нуля.");
        if (maxOutput is <= 0)
            Error(MatrixIssueKind.Contradiction, at + ".maxOutputTokens", "Предел ответа должен быть больше нуля.");
        if (window > 0 && maxOutput > window)
            Error(MatrixIssueKind.Contradiction, at + ".maxOutputTokens", $"Предел ответа {maxOutput} больше окна контекста {window}.");

        bool supportsTools = Bool(cell, at, "supportsTools") ?? false;
        bool enabled = Bool(cell, at, "enabled") ?? true;
        SchemaDelivery delivery = Delivery(cell, at, "schemaDelivery");
        CellAdmission admission = ReadAdmission(cell, at, price);
        CellCooldown? cooldown = ReadCooldown(cell, at);
        (IReadOnlyList<string> Modes, bool Outbound)? access = provider == null ? null : ReadAccess(cell, at, provider);

        return _errors.Count > before || provider == null || providerModel == null || window == null || maxOutput == null || cooldown == null || access == null
            ? null
            : new ModelCell(modelId, provider, providerModel, price, window.Value, maxOutput.Value, supportsTools, enabled, admission, cooldown,
                access.Value.Modes, access.Value.Outbound, delivery, shown);
    }

    /// <summary>Режимы ячейки и выход наружу — от провайдера; поле <c>modes</c> ячейки может их только сузить.</summary>
    private (IReadOnlyList<string> Modes, bool Outbound)? ReadAccess(JsonElement cell, string at, string provider)
    {
        if (_v1)
            return ([ModelMatrix.DefaultMode], true);
        if (!_providers.TryGetValue(provider, out MatrixProvider? declared))
        {
            Error(MatrixIssueKind.UnknownProvider, at + ".provider", $"Провайдера {provider} нет в разделе providers.");
            return null;
        }

        if (!Has(cell, "modes"))
            return (declared.Modes, declared.Outbound);
        string[]? narrowed = ModeList(cell, at, declared.Modes);
        return narrowed == null ? null : (narrowed, declared.Outbound);
    }

    private CellPrice? ReadPrice(JsonElement cell, string at)
    {
        if (!cell.TryGetProperty("price", out JsonElement price) || price.ValueKind == JsonValueKind.Null)
            return null;
        at += ".price";
        if (price.ValueKind != JsonValueKind.Object)
        {
            Error(MatrixIssueKind.Missing, at, "Цена должна быть объектом.");
            return null;
        }

        Fields(price, at, PriceFields);
        decimal? input = NonNegative(price, at, "input");
        decimal? cached = NonNegative(price, at, "cachedInput");
        decimal? output = NonNegative(price, at, "output");
        string? currency = Text(price, at, "currency");
        return input == null || cached == null || output == null || currency == null
            ? null
            : new CellPrice { InputPer1M = input.Value, CachedInputPer1M = cached.Value, OutputPer1M = output.Value, Currency = currency };
    }

    private CellAdmission ReadAdmission(JsonElement cell, string at, CellPrice? price)
    {
        if (!cell.TryGetProperty("admission", out JsonElement admission) || admission.ValueKind == JsonValueKind.Null)
            return new CellAdmission();
        at += ".admission";
        if (admission.ValueKind != JsonValueKind.Object)
        {
            Error(MatrixIssueKind.Missing, at, "Условия допуска должны быть объектом.");
            return new CellAdmission();
        }

        Fields(admission, at, AdmissionFields);
        decimal? limit = admission.TryGetProperty("maxCostPerCall", out JsonElement l) && l.ValueKind != JsonValueKind.Null
            ? NonNegative(admission, at, "maxCostPerCall")
            : null;
        if (limit != null && price == null)
            Error(MatrixIssueKind.Contradiction, at + ".maxCostPerCall", "Предел стоимости без цены ячейки: стоимость не с чем сравнить.");
        string[] roles = Strings(admission, at, "roles");
        string[] kinds = Strings(admission, at, "taskKinds");
        Deprecated(roles, at + ".roles", "у каждой роли своя цепочка в chains — сужение ячейки по роли не нужно");
        Deprecated(kinds, at + ".taskKinds", "виды — в taskKinds раздела, их модели — точные цепочки taskChains");
        return new CellAdmission { MaxCostPerCall = limit, LegacyRoles = roles, LegacyTaskKinds = kinds };
    }

    private void Deprecated(string[] values, string at, string instead)
    {
        if (values.Length > 0)
            _warnings.Add(new MatrixIssue { Kind = MatrixIssueKind.Deprecated, Path = at, Message = $"Поле устарело и удаляется в 5.0: {instead}." });
    }

    private CellCooldown? ReadCooldown(JsonElement cell, string at)
    {
        if (!Object(cell, at, "cooldown", out JsonElement cooldown))
            return null;
        at += ".cooldown";
        Fields(cooldown, at, CooldownFields);
        int? failures = Int(cooldown, at, "failures");
        decimal? seconds = Number(cooldown, at, "seconds");
        if (failures is < 1)
            Error(MatrixIssueKind.Contradiction, at + ".failures", "Сбоев до выключения должно быть не меньше 1.");
        if (seconds is <= 0)
            Error(MatrixIssueKind.Contradiction, at + ".seconds", "Срок выключения должен быть больше нуля.");
        return failures is >= 1 && seconds is > 0
            ? new CellCooldown { FailuresBeforeCooldown = failures.Value, Cooldown = TimeSpan.FromSeconds((double)seconds.Value) }
            : null;
    }

    private void CheckCurrencies(List<ModelCell> cells, string at)
    {
        foreach (IGrouping<string, ModelCell> model in cells.GroupBy(c => c.ModelId))
        {
            string[] currencies = [.. model.Where(c => c.Price != null).Select(c => c.Price!.Currency).Distinct(StringComparer.Ordinal)];
            if (currencies.Length > 1)
                _warnings.Add(new MatrixIssue
                {
                    Kind = MatrixIssueKind.MixedCurrency,
                    Path = $"{at}.models.{model.Key}",
                    Message = $"Ячейки модели {model.Key} в разных валютах ({string.Join(", ", currencies)}): цены не сравниваются, замеры и пределы — в валюте своей ячейки.",
                });
        }
    }
}
