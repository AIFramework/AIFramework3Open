using System.Text;
using System.Text.Json;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.LLM.Core.Models.Common.Requests;

namespace AI.Agents.Interop.Models.Routing;

/// <summary>
/// Старые цепочки «роль → модели» как матрица: на каждую модель цепочки — своя строка с одной ячейкой провайдера
/// <c>default</c>, без цены (стоимость — та, что сообщил порт), без условий и без выключения. Порядок вызовов тот
/// же, что был у старого порта по ролям. Матрица пишется схемой 1 и потому читается с одним режимом
/// <see cref="ModelMatrix.DefaultMode"/>.
/// </summary>
internal static class ChainMatrix
{
    private const string Provider = "default";

    /// <summary>Матрица и порты ячеек по старым цепочкам.</summary>
    /// <exception cref="ArgumentException">Пустая роль, пустая цепочка или пустая модель в ней — как у старого порта.</exception>
    public static (ModelMatrix Matrix, Func<ModelCell, IModelPort> PortOf) From(IReadOnlyDictionary<ModelRole, IReadOnlyList<ModelSlot>> chains)
    {
        ArgumentNullException.ThrowIfNull(chains);
        if (chains.Count == 0)
            throw new ArgumentException("Не задано ни одной роли.", nameof(chains));

        var ports = new Dictionary<string, IModelPort>(StringComparer.Ordinal);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteStartObject("aif");
            json.WriteNumber("schemaVersion", 1);
            json.WriteStartObject("models");
            var order = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach ((ModelRole role, IReadOnlyList<ModelSlot> slots) in chains)
            {
                if (role.Name == null)
                    throw new ArgumentException("Роль модели не задана (default(ModelRole)).", nameof(chains));
                if (slots == null || slots.Count == 0 || slots.Any(s => s == null))
                    throw new ArgumentException($"У роли {role} пустая цепочка или пустая модель в ней.", nameof(chains));

                var ids = new List<string>();
                for (int i = 0; i < slots.Count; i++)
                {
                    string id = $"{role.Name}#{i}:{slots[i].Model}";
                    ids.Add(id);
                    ports[id + "@" + Provider] = slots[i].Port;
                    WriteModel(json, id, slots[i].Model, role.Name);
                }

                order[role.Name] = ids;
            }

            json.WriteEndObject();
            json.WriteStartObject("chains");
            foreach ((string role, List<string> ids) in order)
            {
                json.WriteStartArray(role);
                ids.ForEach(json.WriteStringValue);
                json.WriteEndArray();
            }

            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteEndObject();
        }

        ModelMatrix matrix = ModelMatrix.Load(Encoding.UTF8.GetString(buffer.ToArray()));
        return (matrix, cell => ports[cell.Name]);
    }

    /// <summary>Матрица одной модели у провайдеров по старому порядку <see cref="ProviderPreference"/>.</summary>
    public static (ModelMatrix Matrix, Func<ModelCell, IModelPort> PortOf) FromProviders(
        ModelRole role, string model, ProviderPreference preference, Func<string, IModelPort> portOf)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role.Name, nameof(role));
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(preference);
        ArgumentNullException.ThrowIfNull(portOf);
        if (preference.Sort != null || preference.Quantizations is { Count: > 0 } || preference.RequireParameters == true)
            throw new NotSupportedException("Сортировка, квантование и требование параметров — выбор на стороне OpenRouter; матрицей они не выражаются.");

        string[] providers = [.. (preference.Order ?? []).Where(p => preference.Ignore?.Contains(p, StringComparer.Ordinal) != true)];
        if (providers.Length == 0 || providers.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("В порядке провайдеров нет ни одного провайдера (или есть пустой).", nameof(preference));
        if (providers.Distinct(StringComparer.Ordinal).Count() != providers.Length)
            throw new ArgumentException("Провайдер повторяется в порядке.", nameof(preference));

        var ports = providers.ToDictionary(p => p, p => portOf(p) ?? throw new ArgumentException($"Для провайдера {p} не дан порт.", nameof(portOf)), StringComparer.Ordinal);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteStartObject("aif");
            json.WriteNumber("schemaVersion", 1);
            json.WriteStartObject("models");
            json.WriteStartObject(model);
            json.WriteStartArray("cells");
            foreach (string provider in providers)
                WriteCell(json, provider, model, role.Name);
            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteStartObject("chains");
            json.WriteStartArray(role.Name);
            json.WriteStringValue(model);
            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteEndObject();
        }

        ModelMatrix matrix = ModelMatrix.Load(Encoding.UTF8.GetString(buffer.ToArray()));
        return (matrix, cell => ports[cell.Provider]);
    }

    private static void WriteModel(Utf8JsonWriter json, string id, string model, string role)
    {
        json.WriteStartObject(id);
        json.WriteStartArray("cells");
        WriteCell(json, Provider, model, role);
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteCell(Utf8JsonWriter json, string provider, string model, string role)
    {
        json.WriteStartObject();
        json.WriteString("provider", provider);
        json.WriteString("providerModel", model);
        json.WriteNumber("contextWindow", int.MaxValue);
        // «Без предела»: окно вмещает любой вход плюс ответ до половины int (окно = вход + предел ответа).
        json.WriteNumber("maxOutputTokens", int.MaxValue / 2);
        json.WriteBoolean("supportsTools", true);
        json.WriteStartObject("admission");
        json.WriteStartArray("roles");
        json.WriteStringValue(role);
        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteStartObject("cooldown");
        json.WriteNumber("failures", int.MaxValue);
        json.WriteNumber("seconds", 1);
        json.WriteEndObject();
        json.WriteEndObject();
    }
}
