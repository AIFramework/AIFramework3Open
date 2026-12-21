using System.Text.Json;

namespace AI.Agents.Contracts.Models.Routing;

/// <summary>Ключ строки цепочек: роль × режим × вид задачи; вид <see langword="null"/> — общая строка.</summary>
internal readonly record struct ChainKey(string Role, string Mode, string? TaskKind);

/// <summary>Строки цепочек книги: общие (роль × режим) и точные (роль × режим × вид), перечень видов.</summary>
internal sealed class MatrixChains
{
    /// <summary>Общие строки: роль → режим → модели.</summary>
    public required Dictionary<string, Dictionary<string, string[]>> General { get; init; }

    /// <summary>Точные строки <c>taskChains</c>.</summary>
    public required Dictionary<ChainKey, string[]> Exact { get; init; }

    /// <summary>Объявленные виды; <see langword="null"/> — раздела <c>taskKinds</c> нет, любой вид идет в общую строку.</summary>
    public required string[]? TaskKinds { get; init; }
}

/// <summary>
/// Чтение строк цепочек: общие (схемы 1 и 2), перечень видов и точные строки (схема 2). Ошибки копит общий
/// <see cref="MatrixReader"/>: проверка книги одна, ошибки — все сразу.
/// </summary>
internal sealed class MatrixChainReader(MatrixReader reader, bool v1, IReadOnlyList<MatrixMode> modes, IReadOnlySet<string> brokenModels, List<ModelCell> cells)
{
    public MatrixChains Read(JsonElement aif, string at)
    {
        Dictionary<string, Dictionary<string, string[]>> general = v1 ? ReadChainsV1(aif, at) : ReadChainsV2(aif, at);
        string[]? kinds = v1 ? null : ReadTaskKinds(aif, at);
        Dictionary<ChainKey, string[]> exact = v1 ? [] : ReadTaskChains(aif, at, general, kinds ?? []);
        if (exact.Count > 0 && cells.Any(c => c.Admission.LegacyTaskKinds.Count > 0))
            reader.Error(MatrixIssueKind.ExactWithCellTaskKinds, at + ".taskChains",
                "Точные цепочки и сужение ячеек по виду (admission.taskKinds) в одной книге: выбор по виду должен жить в одном месте — перенесите виды ячеек в taskChains.");
        return new MatrixChains { General = general, Exact = exact, TaskKinds = kinds };
    }

    /// <summary>Схема 1: <c>"роль": [модели]</c> — цепочка режима <see cref="ModelMatrix.DefaultMode"/>; пустая — ошибка, как было.</summary>
    private Dictionary<string, Dictionary<string, string[]>> ReadChainsV1(JsonElement aif, string at)
    {
        var chains = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.Ordinal);
        if (Section(aif, at) is not { } list)
            return chains;

        foreach (JsonProperty chain in Unique(list, at + ".chains"))
        {
            string chainAt = $"{at}.chains.{chain.Name}";
            string[] models = reader.Strings(list, at + ".chains", chain.Name);
            if (models.Length == 0)
            {
                reader.Error(MatrixIssueKind.EmptyChain, chainAt, $"У роли {chain.Name} пустая цепочка.");
                continue;
            }

            CheckChain(chain.Name, MatrixReader.WorkMode, models, chainAt);
            chains[chain.Name] = new Dictionary<string, string[]>(StringComparer.Ordinal) { [ModelMatrix.DefaultMode] = models };
        }

        return chains;
    }

    /// <summary>Схема 2: <c>"роль": { "режим": [модели] }</c>; каждая пара объявлена, пустая цепочка — роль в режиме недоступна.</summary>
    private Dictionary<string, Dictionary<string, string[]>> ReadChainsV2(JsonElement aif, string at)
    {
        var chains = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.Ordinal);
        if (Section(aif, at) is not { } list)
            return chains;

        foreach (JsonProperty role in Unique(list, at + ".chains"))
        {
            string roleAt = $"{at}.chains.{role.Name}";
            if (!reader.Named(role, roleAt, "роли"))
                continue;

            var byMode = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (JsonProperty pair in Unique(role.Value, roleAt))
            {
                string pairAt = $"{roleAt}.{pair.Name}";
                if (Mode(pair.Name, pairAt) is { } mode && Models(role.Value, roleAt, pair, exact: false) is { } models)
                {
                    CheckChain(role.Name, mode, models, pairAt);
                    byMode[mode.Name] = models;
                }
            }

            foreach (MatrixMode mode in modes.Where(m => !role.Value.TryGetProperty(m.Name, out _)))
                reader.Error(MatrixIssueKind.UndeclaredPair, $"{roleAt}.{mode.Name}",
                    $"Не объявлена цепочка роли {role.Name} в режиме {mode.Name}; если роль в режиме недоступна, задайте пустую цепочку [].");
            chains[role.Name] = byMode;
        }

        return chains;
    }

    /// <summary>Раздел <c>chains</c> обязателен и не пуст.</summary>
    private JsonElement? Section(JsonElement aif, string at)
    {
        if (!reader.Object(aif, at, "chains", out JsonElement list))
            return null;
        if (!list.EnumerateObject().Any())
            reader.Error(MatrixIssueKind.EmptyChain, at + ".chains", "Не задано ни одной цепочки.");
        return list;
    }

    /// <summary>Перечень видов задач; <see langword="null"/> — раздела нет.</summary>
    private string[]? ReadTaskKinds(JsonElement aif, string at)
    {
        if (!MatrixReader.Has(aif, "taskKinds"))
            return null;
        string[] kinds = reader.Strings(aif, at, "taskKinds");
        for (int i = 0; i < kinds.Length; i++)
            if (System.Array.IndexOf(kinds, kinds[i]) != i)
                reader.Error(MatrixIssueKind.DuplicateKey, $"{at}.taskKinds[{i}]", $"Вид {kinds[i]} объявлен дважды.");
        return kinds;
    }

    /// <summary>Точные строки: <c>"роль": { "режим": { "вид": [модели] } }</c>.</summary>
    private Dictionary<ChainKey, string[]> ReadTaskChains(
        JsonElement aif, string at, Dictionary<string, Dictionary<string, string[]>> general, string[] kinds)
    {
        var exact = new Dictionary<ChainKey, string[]>();
        if (!MatrixReader.Has(aif, "taskChains") || !reader.Object(aif, at, "taskChains", out JsonElement list))
            return exact;

        foreach (JsonProperty role in Unique(list, at + ".taskChains"))
        {
            string roleAt = $"{at}.taskChains.{role.Name}";
            if (!reader.Named(role, roleAt, "роли"))
                continue;
            if (!general.ContainsKey(role.Name))
                reader.Error(MatrixIssueKind.ExactWithoutGeneral, roleAt, $"Точные цепочки роли {role.Name}, а общей цепочки роли в chains нет.");

            foreach (JsonProperty pair in Unique(role.Value, roleAt))
            {
                string pairAt = $"{roleAt}.{pair.Name}";
                if (!reader.Named(pair, pairAt, "режима") || Mode(pair.Name, pairAt) is not { } mode)
                    continue;

                foreach (JsonProperty kind in Unique(pair.Value, pairAt))
                {
                    string kindAt = $"{pairAt}.{kind.Name}";
                    if (!kinds.Contains(kind.Name, StringComparer.Ordinal))
                        reader.Error(MatrixIssueKind.UndeclaredTaskKind, kindAt, $"Вида {kind.Name} нет в taskKinds.");
                    else if (Models(pair.Value, pairAt, kind, exact: true) is { } models)
                    {
                        CheckChain(role.Name, mode, models, kindAt);
                        exact[new ChainKey(role.Name, mode.Name, kind.Name)] = models;
                    }
                }
            }
        }

        return exact;
    }

    private MatrixMode? Mode(string name, string at)
    {
        MatrixMode? mode = modes.FirstOrDefault(m => m.Name == name);
        if (mode == null)
            reader.Error(MatrixIssueKind.UnknownMode, at, $"Режима {name} нет в разделе modes.");
        return mode;
    }

    /// <summary>Модели строки: массив; общая строка может быть пустой (роль недоступна), точная — нет.</summary>
    private string[]? Models(JsonElement parent, string parentAt, JsonProperty row, bool exact)
    {
        string at = $"{parentAt}.{row.Name}";
        if (row.Value.ValueKind != JsonValueKind.Array)
        {
            reader.Error(MatrixIssueKind.Missing, at, exact
                ? "Точная цепочка должна быть непустым массивом идентификаторов моделей."
                : "Цепочка должна быть массивом идентификаторов моделей; пустой массив — роль в режиме недоступна.");
            return null;
        }

        string[] models = reader.Strings(parent, parentAt, row.Name);
        if (exact && models.Length == 0)
        {
            reader.Error(MatrixIssueKind.EmptyExactChain, at, "Точная цепочка пуста: закрыть роль в режиме — пустая общая цепочка в chains.");
            return null;
        }

        return models;
    }

    /// <summary>Свойства объекта; повтор имени — ошибка <see cref="MatrixIssueKind.DuplicateKey"/>, берется первое.</summary>
    private IEnumerable<JsonProperty> Unique(JsonElement value, string at)
    {
        if (value.ValueKind != JsonValueKind.Object)
            yield break;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (seen.Add(property.Name))
                yield return property;
            else
                reader.Error(MatrixIssueKind.DuplicateKey, $"{at}.{property.Name}", $"Ключ {property.Name} повторен: значение одного из двух потерялось бы.");
    }

    private void CheckChain(string role, MatrixMode mode, string[] models, string at)
    {
        HashSet<string> known = [.. cells.Select(c => c.ModelId)];
        for (int i = 0; i < models.Length; i++)
        {
            string modelAt = $"{at}[{i}]";
            if (System.Array.IndexOf(models, models[i]) != i)
                reader.Error(MatrixIssueKind.Contradiction, modelAt, $"Модель {models[i]} стоит в цепочке роли {role} дважды.");
            else if (!known.Contains(models[i]) && !brokenModels.Contains(models[i]))
                reader.Error(MatrixIssueKind.UnknownModel, modelAt, $"Модели {models[i]} нет в разделе models.");
            else if (!brokenModels.Contains(models[i])
                     && !cells.Any(c => c.ModelId == models[i] && c.Enabled && c.Admission.LegacyAdmits(role, null) && c.AllowedIn(mode.Name)))
                reader.Error(MatrixIssueKind.NoAdmissibleCells, modelAt, v1
                    ? $"У модели {models[i]} нет включенной ячейки, допустимой для роли {role}."
                    : $"У модели {models[i]} нет включенной ячейки, допустимой для роли {role} в режиме {mode.Name}.");
        }
    }
}
