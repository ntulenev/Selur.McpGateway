using System.Text.Json;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Enforces the closed subset of JSON Schema supported for tool arguments.
/// </summary>
internal static class ScalarSchema
{
    /// <summary>
    /// Checks whether every input constraint can be enforced.
    /// </summary>
    /// <param name="schema">
    /// The advertised schema.
    /// </param>
    internal static bool Supports(string schema)
    {
        try
        {
            using var document = JsonDocument.Parse(schema);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Unique(root) ||
                root.EnumerateObject().Any(p =>
                    p.Name is not ("properties" or "type" or "required" or
                    "title" or "description" or "$schema" or "additionalProperties")) ||
                (root.TryGetProperty("type", out var type) &&
                    type.GetString() != "object") ||
                (root.TryGetProperty("additionalProperties", out var extra) &&
                    extra.ValueKind is not (JsonValueKind.True or JsonValueKind.False)))
            {
                return false;
            }
            return !root.TryGetProperty("properties", out var fields) ||
                Unique(fields) && fields.EnumerateObject().All(FieldSupported);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    // Reject values that would round across a policy boundary during decimal conversion.
    private static bool ExactNumber(JsonElement value, out decimal number) =>
        value.TryGetDecimal(out number) &&
            JsonElement.DeepEquals(value, JsonSerializer.SerializeToElement(number));

    private static bool Unique(JsonElement element)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return element.EnumerateObject().All(p => seen.Add(p.Name));
    }

    private static bool FieldSupported(JsonProperty field)
    {
        var rule = field.Value;
        if (!Unique(rule) || !rule.TryGetProperty("type", out var type))
        {
            return false;
        }
        var kind = type.GetString();
        if (kind is not ("string" or "number" or "integer" or "boolean") ||
            field.Name == "project" && kind != "string")
        {
            return false;
        }
        return rule.EnumerateObject().All(p => p.Name switch
        {
            "type" or "description" or "title" or "default" or "examples" => true,
            "enum" => p.Value.ValueKind == JsonValueKind.Array &&
                p.Value.GetArrayLength() > 0,
            "minimum" or "maximum" => kind is "number" or "integer" &&
                ExactNumber(p.Value, out _),
            "minLength" or "maxLength" => kind == "string" &&
                p.Value.TryGetInt32(out var count) && count >= 0,
            _ => false
        });
    }

    /// <summary>
    /// Validates a supplied scalar against its exact declared type and limits.
    /// </summary>
    /// <param name="schema">
    /// The approved schema.
    /// </param>
    /// <param name="value">
    /// The proposed scalar.
    /// </param>
    internal static bool Allows(string schema, Argument value)
    {
        using var document = JsonDocument.Parse(schema);
        return Allows(document.RootElement, value);
    }

    /// <summary>
    /// Checks one scalar against an already parsed supported schema.
    /// </summary>
    /// <param name="schema">
    /// The root of the input schema.
    /// </param>
    /// <param name="value">
    /// The proposed scalar.
    /// </param>
    internal static bool Allows(JsonElement schema, Argument value)
    {
        if (!schema.TryGetProperty("properties", out var fields) ||
            !fields.TryGetProperty(value.Name.Value, out var field))
        {
            return false;
        }
        var type = field.GetProperty("type").GetString();
        var text = value.Value;
        var number = decimal.Zero;
        var valid = type switch
        {
            "string" => value.Kind == TypeCode.String &&
                (!field.TryGetProperty("minLength", out var min) ||
                    text.EnumerateRunes().Count() >= min.GetInt32()) &&
                (!field.TryGetProperty("maxLength", out var max) ||
                    text.EnumerateRunes().Count() <= max.GetInt32()),
            "boolean" => value.Kind == TypeCode.Boolean && text is "true" or "false",
            "integer" or "number" => value.Kind == TypeCode.Decimal &&
                ExactNumber(JsonSerializer.Deserialize<JsonElement>(text), out number) &&
                (type != "integer" || decimal.IsInteger(number)) &&
                (!field.TryGetProperty("minimum", out var low) ||
                    number >= low.GetDecimal()) &&
                (!field.TryGetProperty("maximum", out var high) ||
                    number <= high.GetDecimal()),
            _ => false
        };
        return valid && (!field.TryGetProperty("enum", out var choices) ||
            choices.EnumerateArray().Any(item =>
            item.ValueKind switch
            {
                JsonValueKind.String => type == "string" && item.GetString() == text,
                JsonValueKind.Number => type is "integer" or "number" &&
                    ExactNumber(item, out var n) && n == number,
                JsonValueKind.True or JsonValueKind.False =>
                    type == "boolean" && item.GetRawText() == text,
                _ => false
            }));
    }
}
