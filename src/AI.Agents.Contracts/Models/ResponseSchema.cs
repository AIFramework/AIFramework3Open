using System.Text.Json;

namespace AI.Agents.Contracts.Models;

/// <summary>
/// Схема ответа модели, проверенная при загрузке: подмножество JSON Schema (draft 2020-12), которого хватает модели
/// документа. Значение сверяется с ней <see cref="Check(JsonElement)"/>.
/// </summary>
/// <remarks>
/// <para>
/// Ключевые слова: <c>type</c> (одна строка: object, array, string, number, integer, boolean, null), <c>required</c>,
/// <c>properties</c>, <c>additionalProperties</c> (false или схема), <c>items</c> (схема), <c>enum</c>, <c>const</c>,
/// <c>oneOf</c>, <c>anyOf</c>, <c>minItems</c>, <c>maxItems</c>, <c>minLength</c>, <c>maxLength</c>, <c>minimum</c>,
/// <c>maximum</c>, <c>$ref</c> (только <c>#/$defs/имя</c>, рекурсия разрешена), <c>$defs</c>. Пометки <c>title</c>,
/// <c>description</c>, <c>$schema</c>, <c>$id</c>, <c>$comment</c> допускаются и ничего не проверяют.
/// </para>
/// <para>
/// Любое другое слово (pattern, format, allOf, not, if, uniqueItems, default, массив типов) — ошибка загрузки, а не
/// пропуск: незамеченное условие схемы пропустило бы неверный ответ. «Может быть null» — <c>anyOf</c> с
/// <c>{"type":"null"}</c>.
/// </para>
/// </remarks>
public sealed class ResponseSchema
{
    /// <summary>Предел вложенности значения по умолчанию.</summary>
    public const int DefaultMaxDepth = 32;

    private static readonly HashSet<string> Notes = new(StringComparer.Ordinal) { "title", "description", "$schema", "$id", "$comment" };
    private static readonly HashSet<string> Types = new(StringComparer.Ordinal) { "object", "array", "string", "number", "integer", "boolean", "null" };
    private const string RefPrefix = "#/$defs/";

    private readonly Dictionary<string, JsonElement> _defs;

    private ResponseSchema(JsonElement source, string? name, int maxDepth, Dictionary<string, JsonElement> defs)
    {
        Source = source;
        Name = name;
        MaxDepth = maxDepth;
        _defs = defs;
    }

    /// <summary>Имя схемы (для журнала и <c>json_schema.name</c> провайдера); <see langword="null"/>: не задано.</summary>
    public string? Name { get; }

    /// <summary>Схема как пришла.</summary>
    public JsonElement Source { get; }

    /// <summary>Предел вложенности значения: глубже — нарушение <c>depth</c>, а не обход без конца.</summary>
    public int MaxDepth { get; }

    /// <summary>Загружает и проверяет схему.</summary>
    /// <param name="schema">JSON Schema.</param>
    /// <param name="name">Имя схемы; <see langword="null"/>: не задано.</param>
    /// <param name="maxDepth">Предел вложенности значения, не меньше 1.</param>
    /// <returns>Схема.</returns>
    /// <exception cref="ArgumentException">
    /// Незнакомое ключевое слово, не тот вид значения ключевого слова, ссылка не на <c>#/$defs/…</c> или на
    /// несуществующее определение. В тексте — путь в схеме и слово.
    /// </exception>
    public static ResponseSchema Load(JsonElement schema, string? name = null, int maxDepth = DefaultMaxDepth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDepth, 1);
        JsonElement source = schema.Clone();
        var defs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (source.ValueKind == JsonValueKind.Object && source.TryGetProperty("$defs", out JsonElement list))
        {
            Expect(list.ValueKind == JsonValueKind.Object, "$.$defs", "$defs", "объект определений");
            foreach (JsonProperty def in list.EnumerateObject())
                defs[def.Name] = def.Value;
        }

        LoadNode(source, "$", defs, root: true);
        return new ResponseSchema(source, name, maxDepth, defs);
    }

    /// <summary>Сверяет значение со схемой.</summary>
    /// <param name="value">Значение.</param>
    /// <returns>Нарушения; пусто — значение верно.</returns>
    public IReadOnlyList<SchemaIssue> Check(JsonElement value)
    {
        var issues = new List<SchemaIssue>();
        CheckNode(Source, value, "$", 0, issues);
        return issues;
    }

    private static void LoadNode(JsonElement node, string at, Dictionary<string, JsonElement> defs, bool root = false)
    {
        if (node.ValueKind == JsonValueKind.True || node.ValueKind == JsonValueKind.False)
            return;
        Expect(node.ValueKind == JsonValueKind.Object, at, "schema", "схема — объект");
        foreach (JsonProperty word in node.EnumerateObject())
        {
            string path = at + "." + word.Name;
            JsonElement v = word.Value;
            switch (word.Name)
            {
                case "type":
                    Expect(v.ValueKind == JsonValueKind.String && Types.Contains(v.GetString()!), path, "type", "одно имя типа строкой");
                    break;
                case "required":
                    Expect(v.ValueKind == JsonValueKind.Array && v.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String), path, "required", "массив имен");
                    break;
                case "properties":
                    Expect(v.ValueKind == JsonValueKind.Object, path, "properties", "объект схем");
                    foreach (JsonProperty p in v.EnumerateObject())
                        LoadNode(p.Value, path + "." + p.Name, defs);
                    break;
                case "additionalProperties":
                case "items":
                    LoadNode(v, path, defs);
                    break;
                case "enum":
                    Expect(v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0, path, "enum", "непустой массив");
                    break;
                case "const":
                    break;
                case "oneOf":
                case "anyOf":
                    Expect(v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0, path, word.Name, "непустой массив схем");
                    int i = 0;
                    foreach (JsonElement branch in v.EnumerateArray())
                        LoadNode(branch, $"{path}[{i++}]", defs);
                    break;
                case "minItems" or "maxItems" or "minLength" or "maxLength":
                    Expect(v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) && n >= 0, path, word.Name, "целое не меньше 0");
                    break;
                case "minimum" or "maximum":
                    Expect(v.ValueKind == JsonValueKind.Number, path, word.Name, "число");
                    break;
                case "$ref":
                    string? target = v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    Expect(target != null && target.StartsWith(RefPrefix, StringComparison.Ordinal) && defs.ContainsKey(target[RefPrefix.Length..]),
                        path, "$ref", "ссылка #/$defs/имя на существующее определение");
                    break;
                case "$defs":
                    Expect(root, path, "$defs", "определения только в корне схемы");
                    foreach (JsonProperty def in v.EnumerateObject())
                        LoadNode(def.Value, path + "." + def.Name, defs);
                    break;
                default:
                    Expect(Notes.Contains(word.Name), path, word.Name, "ключевое слово из поддерживаемых (см. ResponseSchema)");
                    break;
            }
        }
    }

    private static void Expect(bool ok, string at, string keyword, string expected)
    {
        if (!ok)
            throw new ArgumentException($"Схема ответа не загружена: {at}: «{keyword}» — ожидалось {expected}.");
    }

    private void CheckNode(JsonElement node, JsonElement value, string at, int depth, List<SchemaIssue> issues)
    {
        if (node.ValueKind == JsonValueKind.True)
            return;
        if (node.ValueKind == JsonValueKind.False)
        {
            issues.Add(Issue(at, "false", "ничего (поле запрещено)", value));
            return;
        }

        if (depth > MaxDepth)
        {
            issues.Add(new SchemaIssue { Path = at, Keyword = "depth", Expected = $"вложенность не глубже {MaxDepth}", Actual = "глубже" });
            return;
        }

        foreach (JsonProperty word in node.EnumerateObject())
        {
            JsonElement v = word.Value;
            switch (word.Name)
            {
                case "$ref":
                    CheckNode(_defs[v.GetString()![RefPrefix.Length..]], value, at, depth, issues);
                    break;
                case "type":
                    if (!IsType(value, v.GetString()!))
                        issues.Add(Issue(at, "type", "тип " + v.GetString(), value));
                    break;
                case "enum":
                    if (!v.EnumerateArray().Any(x => JsonEquals(x, value)))
                        issues.Add(Issue(at, "enum", "одно из [" + string.Join(", ", v.EnumerateArray().Select(Show)) + "]", value));
                    break;
                case "const":
                    if (!JsonEquals(v, value))
                        issues.Add(Issue(at, "const", Show(v), value));
                    break;
                case "minimum" or "maximum" when value.ValueKind == JsonValueKind.Number:
                    bool low = word.Name == "minimum";
                    if (low ? value.GetDouble() < v.GetDouble() : value.GetDouble() > v.GetDouble())
                        issues.Add(Issue(at, word.Name, (low ? "не меньше " : "не больше ") + v.GetRawText(), value));
                    break;
                case "minLength" or "maxLength" when value.ValueKind == JsonValueKind.String:
                    CheckCount(at, word.Name, value.GetString()!.EnumerateRunes().Count(), v.GetInt32(), "символов", value, issues);
                    break;
                case "minItems" or "maxItems" when value.ValueKind == JsonValueKind.Array:
                    CheckCount(at, word.Name, value.GetArrayLength(), v.GetInt32(), "элементов", value, issues);
                    break;
                case "items" when value.ValueKind == JsonValueKind.Array:
                    int i = 0;
                    foreach (JsonElement item in value.EnumerateArray())
                        CheckNode(v, item, $"{at}[{i++}]", depth + 1, issues);
                    break;
                case "required" when value.ValueKind == JsonValueKind.Object:
                    foreach (JsonElement name in v.EnumerateArray())
                        if (!value.TryGetProperty(name.GetString()!, out _))
                            issues.Add(new SchemaIssue { Path = Child(at, name.GetString()!), Keyword = "required", Expected = "обязательное поле" });
                    break;
                case "properties" when value.ValueKind == JsonValueKind.Object:
                    foreach (JsonProperty p in v.EnumerateObject())
                        if (value.TryGetProperty(p.Name, out JsonElement field))
                            CheckNode(p.Value, field, Child(at, p.Name), depth + 1, issues);
                    break;
                case "additionalProperties" when value.ValueKind == JsonValueKind.Object:
                    bool declared = node.TryGetProperty("properties", out JsonElement props);
                    foreach (JsonProperty field in value.EnumerateObject())
                    {
                        if (declared && props.TryGetProperty(field.Name, out _))
                            continue;
                        if (v.ValueKind == JsonValueKind.False)
                            issues.Add(Issue(Child(at, field.Name), "additionalProperties", "поля нет в схеме — убрать", field.Value));
                        else
                            CheckNode(v, field.Value, Child(at, field.Name), depth + 1, issues);
                    }

                    break;
                case "oneOf" or "anyOf":
                    CheckBranches(word.Name, v, value, at, depth, issues);
                    break;
            }
        }
    }

    /// <summary>
    /// oneOf — ровно одна ветка, anyOf — хотя бы одна. Ни одной: нарушение ветвления и нарушения ближайшей ветки (с
    /// наименьшим их числом), чтобы замечание модели называло поле, а не «ни одна из схем».
    /// </summary>
    private void CheckBranches(string keyword, JsonElement branches, JsonElement value, string at, int depth, List<SchemaIssue> issues)
    {
        List<SchemaIssue>[] results = [.. branches.EnumerateArray().Select(branch =>
        {
            var found = new List<SchemaIssue>();
            CheckNode(branch, value, at, depth, found);
            return found;
        })];

        int passed = results.Count(r => r.Count == 0);
        if (passed == 1 || (passed > 1 && keyword == "anyOf"))
            return;

        if (passed > 1)
        {
            issues.Add(new SchemaIssue { Path = at, Keyword = keyword, Expected = "значение ровно одной ветки oneOf", Actual = $"подходит к {passed} веткам" });
            return;
        }

        issues.Add(Issue(at, keyword, keyword == "oneOf" ? "значение ровно одной ветки oneOf" : "значение хотя бы одной ветки anyOf", value));
        issues.AddRange(results.OrderBy(r => r.Count).First());
    }

    private static void CheckCount(string at, string keyword, int count, int limit, string unit, JsonElement value, List<SchemaIssue> issues)
    {
        bool low = keyword.StartsWith("min", StringComparison.Ordinal);
        if (low ? count < limit : count > limit)
            issues.Add(Issue(at, keyword, $"{(low ? "не меньше" : "не больше")} {limit} {unit}", value, $"{count} {unit}"));
    }

    private static bool IsType(JsonElement value, string type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && IsWhole(value),
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Тип схемы проверен при загрузке."),
    };

    private static bool IsWhole(JsonElement number) =>
        number.TryGetDecimal(out decimal d) ? d == decimal.Truncate(d) : Math.Abs(number.GetDouble() % 1) == 0;

    /// <summary>Равенство значений JSON по смыслу: числа — по величине (1 и 1.0 равны), объекты — без учета порядка полей.</summary>
    private static bool JsonEquals(JsonElement a, JsonElement b)
    {
        if (a.ValueKind != b.ValueKind)
            return false;
        return a.ValueKind switch
        {
            JsonValueKind.Number => a.TryGetDecimal(out decimal x) && b.TryGetDecimal(out decimal y) ? x == y : a.GetDouble().Equals(b.GetDouble()),
            JsonValueKind.String => a.GetString() == b.GetString(),
            JsonValueKind.Array => a.GetArrayLength() == b.GetArrayLength() && a.EnumerateArray().Zip(b.EnumerateArray()).All(p => JsonEquals(p.First, p.Second)),
            JsonValueKind.Object => a.EnumerateObject().Count() == b.EnumerateObject().Count()
                                    && a.EnumerateObject().All(p => b.TryGetProperty(p.Name, out JsonElement o) && JsonEquals(p.Value, o)),
            _ => true,
        };
    }

    private static SchemaIssue Issue(string at, string keyword, string expected, JsonElement value, string? actual = null) =>
        new() { Path = at, Keyword = keyword, Expected = expected, Actual = actual ?? Show(value) };

    private static string Show(JsonElement value)
    {
        string text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        return text.Length <= 60 ? text : text[..60] + "…";
    }

    /// <summary>Путь поля в записи JSONPath, как у <c>json_path</c> в Python jsonschema: простое имя через точку, прочее — <c>['…']</c>.</summary>
    private static string Child(string at, string name) =>
        IsPlainName(name) ? at + "." + name : at + "['" + name.Replace("\\", "\\\\").Replace("'", "\\'") + "']";

    private static bool IsPlainName(string name) =>
        name.Length > 0 && char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
}

/// <summary>Нарушение схемы ответа: где, какое ключевое слово, что ожидалось и что пришло.</summary>
public sealed record SchemaIssue
{
    /// <summary>Путь в значении, например <c>$.pages[0].blocks[0].part</c>.</summary>
    public required string Path { get; init; }

    /// <summary>Ключевое слово схемы (<c>enum</c>, <c>required</c>, …), <c>json</c> — в ответе нет JSON, <c>depth</c> — вложенность глубже предела.</summary>
    public required string Keyword { get; init; }

    /// <summary>Что ожидалось, словами.</summary>
    public required string Expected { get; init; }

    /// <summary>Что пришло; <see langword="null"/>: поля нет.</summary>
    public string? Actual { get; init; }

    /// <summary>Замечание для модели и человека: «поле $.x: ожидалось …, пришло …».</summary>
    public override string ToString() =>
        $"поле {Path}: ожидалось {Expected}" + (Actual == null ? ", поля нет" : $", пришло «{Actual}»") + $" ({Keyword})";
}
