using System.Text.Json;
using System.Text.Json.Serialization;

namespace AI.Agents.Contracts.Models.Routing;

/// <summary>
/// Матрица «модель × провайдер»: модели с ячейками и цепочки моделей по ролям. Читается из раздела <c>aif</c>
/// файла продукта и проверяется целиком при загрузке, а не во время хода.
/// </summary>
/// <remarks>
/// <para>
/// Файл продукта один, разделов в нем несколько, у каждого своя версия схемы. AIF читает только <c>aif</c>;
/// остальные разделы (например, раздел маршрутизатора продукта) ссылаются на идентификаторы моделей AIF, и AIF их
/// не читает и не проверяет.
/// </para>
/// <para>
/// Схема раздела, версия 1:
/// <c>{ "schemaVersion": 1, "models": { "&lt;id&gt;": { "cells": [ ячейка… ] } }, "chains": { "&lt;роль&gt;": [ "&lt;id&gt;", … ] } }</c>.
/// Ячейка: <c>provider</c>, <c>providerModel</c>, <c>price</c> (необязательно: <c>input</c>, <c>cachedInput</c>,
/// <c>output</c> за 1 млн токенов и <c>currency</c>), <c>contextWindow</c>, <c>maxOutputTokens</c>,
/// <c>supportsTools</c> (по умолчанию false), <c>enabled</c> (по умолчанию true), <c>admission</c> (необязательно:
/// <c>maxCostPerCall</c>, <c>roles</c>, <c>taskKinds</c>), <c>cooldown</c> (<c>failures</c>, <c>seconds</c>).
/// Незнакомое поле — ошибка: опечатка не должна тихо выключать условие.
/// </para>
/// </remarks>
public sealed class ModelMatrix
{
    /// <summary>Поддерживаемая версия схемы раздела.</summary>
    public const int CurrentSchemaVersion = 1;

    private readonly Dictionary<string, string[]> _chains;
    private readonly Dictionary<string, ModelCell[]> _cellsByModel;
    private readonly Dictionary<string, ModelCell> _cellsByName;

    private ModelMatrix(
        int schemaVersion, IReadOnlyList<ModelCell> cells, Dictionary<string, string[]> chains, IReadOnlyList<MatrixIssue> warnings)
    {
        SchemaVersion = schemaVersion;
        Cells = cells;
        Warnings = warnings;
        _chains = chains;
        _cellsByModel = cells.GroupBy(c => c.ModelId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        _cellsByName = cells.ToDictionary(c => c.Name, StringComparer.Ordinal);
    }

    /// <summary>Версия схемы раздела.</summary>
    public int SchemaVersion { get; }

    /// <summary>Все ячейки в порядке файла, включая выключенные.</summary>
    public IReadOnlyList<ModelCell> Cells { get; }

    /// <summary>Предупреждения загрузки: матрица рабочая, но человеку стоит посмотреть.</summary>
    public IReadOnlyList<MatrixIssue> Warnings { get; }

    /// <summary>Роли, у которых есть цепочка.</summary>
    public IReadOnlyCollection<string> Roles => _chains.Keys;

    /// <summary>Читает раздел <c>aif</c> файла продукта и проверяет его.</summary>
    /// <param name="json">Текст файла продукта.</param>
    /// <returns>Матрица; предупреждения — в <see cref="Warnings"/>.</returns>
    /// <exception cref="InvalidDataException">
    /// В матрице ошибки: в тексте все сразу, а не первая, у каждой путь в JSON. Списком их дает <see cref="Validate"/>.
    /// </exception>
    public static ModelMatrix Load(string json)
    {
        (MatrixValidation validation, ModelMatrix? matrix) = Parse(json);
        return matrix ?? throw new InvalidDataException(
            "Матрица моделей не загружена:" + Environment.NewLine + string.Join(Environment.NewLine, validation.Errors));
    }

    /// <summary>Та же проверка, что у <see cref="Load"/>, без исключения: для редактора и консольной команды.</summary>
    /// <param name="json">Текст файла продукта.</param>
    public static MatrixValidation Validate(string json) => Parse(json).Validation;

    /// <summary>Цепочка моделей роли по порядку.</summary>
    /// <param name="role">Роль.</param>
    /// <exception cref="ArgumentException">У роли нет цепочки.</exception>
    public IReadOnlyList<string> ChainOf(ModelRole role) =>
        _chains.TryGetValue(role.Name ?? "", out string[]? chain)
            ? chain
            : throw new ArgumentException($"У роли {role} нет цепочки в матрице.", nameof(role));

    /// <summary>Ячейки модели в порядке файла (статический порядок), включая выключенные.</summary>
    /// <param name="modelId">Идентификатор модели.</param>
    /// <exception cref="ArgumentException">Модели нет в матрице.</exception>
    public IReadOnlyList<ModelCell> CellsOf(string modelId) =>
        _cellsByModel.TryGetValue(modelId, out ModelCell[]? cells)
            ? cells
            : throw new ArgumentException($"Модели «{modelId}» нет в матрице.", nameof(modelId));

    /// <summary>Ячейка по имени <c>модель@провайдер</c>.</summary>
    /// <param name="name">Имя ячейки.</param>
    /// <exception cref="ArgumentException">Ячейки нет в матрице.</exception>
    public ModelCell Cell(string name) =>
        _cellsByName.TryGetValue(name, out ModelCell? cell)
            ? cell
            : throw new ArgumentException($"Ячейки «{name}» нет в матрице.", nameof(name));

    private static (MatrixValidation Validation, ModelMatrix? Matrix) Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var reader = new MatrixReader();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException e)
        {
            reader.Error(MatrixIssueKind.Missing, "$", "Текст не JSON: " + e.Message);
            return (reader.Result(), null);
        }

        using (document)
        {
            ModelMatrix? matrix = reader.Read(document.RootElement);
            MatrixValidation validation = reader.Result();
            return (validation, validation.IsValid ? matrix : null);
        }
    }

    /// <summary>Разбор и проверка раздела: копит все ошибки и предупреждения.</summary>
    private sealed class MatrixReader
    {
        private static readonly string[] SectionFields = ["schemaVersion", "models", "chains"];
        private static readonly string[] ModelFields = ["cells"];
        private static readonly string[] CellFields =
            ["provider", "providerModel", "price", "contextWindow", "maxOutputTokens", "supportsTools", "enabled", "admission", "cooldown"];
        private static readonly string[] PriceFields = ["input", "cachedInput", "output", "currency"];
        private static readonly string[] AdmissionFields = ["maxCostPerCall", "roles", "taskKinds"];
        private static readonly string[] CooldownFields = ["failures", "seconds"];

        private readonly List<MatrixIssue> _errors = [];
        private readonly List<MatrixIssue> _warnings = [];
        private readonly HashSet<string> _brokenModels = new(StringComparer.Ordinal);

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
            Fields(aif, at, SectionFields);
            int version = Int(aif, at, "schemaVersion") ?? 0;
            if (version != CurrentSchemaVersion && Has(aif, "schemaVersion"))
                Error(MatrixIssueKind.SchemaVersion, at + ".schemaVersion", $"Версия схемы {version} не поддерживается; поддерживается {CurrentSchemaVersion}.");

            List<ModelCell> cells = ReadModels(aif, at);
            Dictionary<string, string[]> chains = ReadChains(aif, at, cells);
            CheckCurrencies(cells, at);
            return new ModelMatrix(version, cells, chains, _warnings);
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
                if (string.IsNullOrWhiteSpace(model.Name))
                {
                    Error(MatrixIssueKind.Missing, modelAt, "Пустой идентификатор модели.");
                    continue;
                }

                if (model.Value.ValueKind != JsonValueKind.Object)
                {
                    Error(MatrixIssueKind.Missing, modelAt, "Модель должна быть объектом с полем cells.");
                    continue;
                }

                Fields(model.Value, modelAt, ModelFields);
                if (!Array(model.Value, modelAt, "cells", out JsonElement list))
                    continue;
                if (list.GetArrayLength() == 0)
                    Error(MatrixIssueKind.Missing, modelAt + ".cells", "У модели нет ни одной ячейки.");

                int index = 0;
                foreach (JsonElement cell in list.EnumerateArray())
                {
                    string cellAt = $"{modelAt}.cells[{index++}]";
                    ModelCell? read = ReadCell(model.Name, cell, cellAt);
                    if (read == null)
                        _brokenModels.Add(model.Name);
                    else
                    {
                        if (cells.Any(c => c.Name == read.Name))
                            Error(MatrixIssueKind.Contradiction, cellAt + ".provider", $"Ячейка {read.Name} задана дважды.");
                        else
                            cells.Add(read);
                    }
                }
            }

            return cells;
        }

        private ModelCell? ReadCell(string modelId, JsonElement cell, string at)
        {
            if (cell.ValueKind != JsonValueKind.Object)
            {
                Error(MatrixIssueKind.Missing, at, "Ячейка должна быть объектом.");
                return null;
            }

            int before = _errors.Count;
            Fields(cell, at, CellFields);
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
            CellAdmission admission = ReadAdmission(cell, at, price);
            CellCooldown? cooldown = ReadCooldown(cell, at);

            return _errors.Count > before || provider == null || providerModel == null || window == null || maxOutput == null || cooldown == null
                ? null
                : new ModelCell(modelId, provider, providerModel, price, window.Value, maxOutput.Value, supportsTools, enabled, admission, cooldown);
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
                return new CellAdmission { Roles = [], TaskKinds = [] };
            at += ".admission";
            if (admission.ValueKind != JsonValueKind.Object)
            {
                Error(MatrixIssueKind.Missing, at, "Условия допуска должны быть объектом.");
                return new CellAdmission { Roles = [], TaskKinds = [] };
            }

            Fields(admission, at, AdmissionFields);
            decimal? limit = admission.TryGetProperty("maxCostPerCall", out JsonElement l) && l.ValueKind != JsonValueKind.Null
                ? NonNegative(admission, at, "maxCostPerCall")
                : null;
            if (limit != null && price == null)
                Error(MatrixIssueKind.Contradiction, at + ".maxCostPerCall", "Предел стоимости без цены ячейки: стоимость не с чем сравнить.");
            return new CellAdmission { MaxCostPerCall = limit, Roles = Strings(admission, at, "roles"), TaskKinds = Strings(admission, at, "taskKinds") };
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

        private Dictionary<string, string[]> ReadChains(JsonElement aif, string at, List<ModelCell> cells)
        {
            var chains = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!Object(aif, at, "chains", out JsonElement list))
                return chains;
            if (!list.EnumerateObject().Any())
                Error(MatrixIssueKind.EmptyChain, at + ".chains", "Не задано ни одной цепочки.");

            HashSet<string> known = [.. cells.Select(c => c.ModelId)];
            foreach (JsonProperty chain in list.EnumerateObject())
            {
                string chainAt = $"{at}.chains.{chain.Name}";
                string[] models = Strings(list, at + ".chains", chain.Name);
                if (models.Length == 0)
                {
                    Error(MatrixIssueKind.EmptyChain, chainAt, $"У роли {chain.Name} пустая цепочка.");
                    continue;
                }

                for (int i = 0; i < models.Length; i++)
                {
                    string modelAt = $"{chainAt}[{i}]";
                    if (System.Array.IndexOf(models, models[i]) != i)
                        Error(MatrixIssueKind.Contradiction, modelAt, $"Модель {models[i]} стоит в цепочке роли {chain.Name} дважды.");
                    else if (!known.Contains(models[i]) && !_brokenModels.Contains(models[i]))
                        Error(MatrixIssueKind.UnknownModel, modelAt, $"Модели {models[i]} нет в разделе models.");
                    else if (!_brokenModels.Contains(models[i]) && !cells.Any(c => c.ModelId == models[i] && c.Enabled && c.Admission.Admits(chain.Name, null)))
                        Error(MatrixIssueKind.NoAdmissibleCells, modelAt, $"У модели {models[i]} нет включенной ячейки, допустимой для роли {chain.Name}.");
                }

                chains[chain.Name] = models;
            }

            return chains;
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

        private void Fields(JsonElement obj, string at, string[] allowed)
        {
            foreach (JsonProperty property in obj.EnumerateObject())
                if (!allowed.Contains(property.Name))
                    Error(MatrixIssueKind.UnknownField, $"{at}.{property.Name}", $"Незнакомое поле {property.Name}; допустимы: {string.Join(", ", allowed)}.");
        }

        private static bool Has(JsonElement obj, string name) => obj.TryGetProperty(name, out _);

        private bool Required(JsonElement obj, string at, string name, out JsonElement value)
        {
            if (obj.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null)
                return true;
            Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Нет обязательного поля {name}.");
            return false;
        }

        private bool Object(JsonElement obj, string at, string name, out JsonElement value)
        {
            if (!Required(obj, at, name, out value))
                return false;
            if (value.ValueKind == JsonValueKind.Object)
                return true;
            Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} должно быть объектом.");
            return false;
        }

        private bool Array(JsonElement obj, string at, string name, out JsonElement value)
        {
            if (!Required(obj, at, name, out value))
                return false;
            if (value.ValueKind == JsonValueKind.Array)
                return true;
            Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} должно быть массивом.");
            return false;
        }

        private string? Text(JsonElement obj, string at, string name)
        {
            if (!Required(obj, at, name, out JsonElement value))
                return null;
            if (value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()))
                return value.GetString();
            Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} должно быть непустой строкой.");
            return null;
        }

        private decimal? Number(JsonElement obj, string at, string name)
        {
            if (!Required(obj, at, name, out JsonElement value))
                return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out decimal number))
                return number;
            Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} должно быть числом.");
            return null;
        }

        private decimal? NonNegative(JsonElement obj, string at, string name)
        {
            decimal? number = Number(obj, at, name);
            if (number is < 0)
            {
                Error(MatrixIssueKind.Contradiction, $"{at}.{name}", $"Поле {name} не может быть отрицательным.");
                return null;
            }

            return number;
        }

        private int? Int(JsonElement obj, string at, string name)
        {
            if (!Required(obj, at, name, out JsonElement value))
                return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number))
                return number;
            Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} должно быть целым числом.");
            return null;
        }

        private bool? Bool(JsonElement obj, string at, string name)
        {
            if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
                return null;
            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return value.GetBoolean();
            Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} должно быть true или false.");
            return null;
        }

        private string[] Strings(JsonElement obj, string at, string name)
        {
            if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
                return [];
            if (value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(v => v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())))
                return [.. value.EnumerateArray().Select(v => v.GetString()!)];
            Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} должно быть массивом непустых строк.");
            return [];
        }
    }
}

/// <summary>Итог проверки матрицы: ошибки запрещают загрузку, предупреждения — нет.</summary>
public sealed record MatrixValidation
{
    /// <summary>Ошибки.</summary>
    public required IReadOnlyList<MatrixIssue> Errors { get; init; }

    /// <summary>Предупреждения.</summary>
    public required IReadOnlyList<MatrixIssue> Warnings { get; init; }

    /// <summary>Ошибок нет: матрица загрузится.</summary>
    public bool IsValid => Errors.Count == 0;
}

/// <summary>Замечание проверки матрицы.</summary>
public sealed record MatrixIssue
{
    /// <summary>Вид.</summary>
    public required MatrixIssueKind Kind { get; init; }

    /// <summary>Путь в JSON, например <c>$.aif.models.m-small.cells[0].price.input</c>.</summary>
    public required string Path { get; init; }

    /// <summary>Объяснение для человека.</summary>
    public required string Message { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"{Path}: {Message}";
}

/// <summary>Вид замечания проверки матрицы.</summary>
[JsonConverter(typeof(StrictEnumConverter<MatrixIssueKind>))]
public enum MatrixIssueKind
{
    /// <summary>Не задано.</summary>
    Unknown = 0,

    /// <summary>Ошибка: версия схемы не поддерживается.</summary>
    SchemaVersion,

    /// <summary>Ошибка: нет обязательного поля или у него не тот вид.</summary>
    Missing,

    /// <summary>Ошибка: незнакомое поле (опечатка не должна тихо выключать условие).</summary>
    UnknownField,

    /// <summary>
    /// Ошибка: противоречие — ячейка задана дважды, модель дважды в цепочке, отрицательная цена, окно или предел
    /// ответа не больше нуля, ответ больше окна, N &lt; 1, T ≤ 0, предел стоимости без цены.
    /// </summary>
    Contradiction,

    /// <summary>Ошибка: у роли пустая цепочка либо цепочек нет.</summary>
    EmptyChain,

    /// <summary>Ошибка: в цепочке модель, которой нет в разделе models.</summary>
    UnknownModel,

    /// <summary>Ошибка: у модели нет включенной ячейки, допустимой для роли, в чьей цепочке она стоит.</summary>
    NoAdmissibleCells,

    /// <summary>
    /// Предупреждение: ячейки одной модели в разных валютах. Цены не сравниваются; замеры и пределы — в валюте
    /// своей ячейки.
    /// </summary>
    MixedCurrency,
}
