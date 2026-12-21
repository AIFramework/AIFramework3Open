using System.Text.Json;

namespace AI.Agents.Contracts.Models.Routing;

/// <summary>Поля JSON раздела: каждое нарушение — ошибка с путем, разбор продолжается.</summary>
internal sealed partial class MatrixReader
{
    private void Fields(JsonElement obj, string at, string[] allowed)
    {
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!allowed.Contains(property.Name))
                Error(MatrixIssueKind.UnknownField, $"{at}.{property.Name}", $"Незнакомое поле {property.Name}; допустимы: {string.Join(", ", allowed)}.");
    }

    /// <summary>Именованный объект раздела (модель, режим, провайдер, роль): непустое имя, значение — объект.</summary>
    internal bool Named(JsonProperty property, string at, string what)
    {
        if (string.IsNullOrWhiteSpace(property.Name))
        {
            Error(MatrixIssueKind.Missing, at, $"Пустой идентификатор {what}.");
            return false;
        }

        if (property.Value.ValueKind == JsonValueKind.Object)
            return true;
        Error(MatrixIssueKind.Missing, at, what == "модели" ? "Модель должна быть объектом с полем cells." : $"Описание {what} должно быть объектом.");
        return false;
    }

    internal static bool Has(JsonElement obj, string name) => obj.TryGetProperty(name, out _);

    private bool Required(JsonElement obj, string at, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null)
            return true;
        Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Нет обязательного поля {name}.");
        return false;
    }

    internal bool Object(JsonElement obj, string at, string name, out JsonElement value)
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

    /// <summary>Способы выдачи ответа по схеме, как они пишутся в книге.</summary>
    private static readonly Dictionary<string, SchemaDelivery> Deliveries = new(StringComparer.Ordinal)
    {
        ["native_schema"] = SchemaDelivery.NativeSchema,
        ["tool_call"] = SchemaDelivery.ToolCall,
        ["text"] = SchemaDelivery.Text,
    };

    /// <summary>Способ выдачи ответа по схеме; поля нет — родной режим провайдера, как было до поля.</summary>
    private SchemaDelivery Delivery(JsonElement obj, string at, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return SchemaDelivery.NativeSchema;
        if (value.ValueKind == JsonValueKind.String && Deliveries.TryGetValue(value.GetString()!, out SchemaDelivery delivery))
            return delivery;
        Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} — одно из: {string.Join(", ", Deliveries.Keys)}.");
        return SchemaDelivery.Unknown;
    }

    /// <summary>Обязательный флаг: умолчания нет, решение о выходе наружу пишется явно.</summary>
    private bool? RequiredBool(JsonElement obj, string at, string name) =>
        Required(obj, at, name, out _) ? Bool(obj, at, name) : null;

    internal string[] Strings(JsonElement obj, string at, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return [];
        if (value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(v => v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())))
            return [.. value.EnumerateArray().Select(v => v.GetString()!)];
        Error(MatrixIssueKind.Missing, $"{at}.{name}", $"Поле {name} должно быть массивом непустых строк.");
        return [];
    }
}
