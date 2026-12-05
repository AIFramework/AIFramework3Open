using System.Text;
using System.Text.Json;
using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;

namespace AI.Agents.Interop.Models.Routing;

/// <summary>
/// Старые цепочки «роль → модели» как матрица: на каждую модель цепочки — своя строка с одной ячейкой провайдера
/// <c>default</c>, без цены (стоимость — та, что сообщил порт), без условий и без выключения. Порядок вызовов тот
/// же, что был у старого порта по ролям.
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
            json.WriteNumber("schemaVersion", ModelMatrix.CurrentSchemaVersion);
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

    private static void WriteModel(Utf8JsonWriter json, string id, string model, string role)
    {
        json.WriteStartObject(id);
        json.WriteStartArray("cells");
        json.WriteStartObject();
        json.WriteString("provider", Provider);
        json.WriteString("providerModel", model);
        json.WriteNumber("contextWindow", int.MaxValue);
        json.WriteNumber("maxOutputTokens", int.MaxValue);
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
        json.WriteEndArray();
        json.WriteEndObject();
    }
}
