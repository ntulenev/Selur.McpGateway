using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Compares catalog schemas without depending on JSON object member order.
/// </summary>
public static class SchemaComparison
{
    /// <summary>
    /// Checks whether two schemas describe the same catalog definition.
    /// </summary>
    /// <param name="left">
    /// The published schema.
    /// </param>
    /// <param name="right">
    /// The discovered schema.
    /// </param>
    public static bool Equivalent(string left, string right) =>
        left == right || ComparisonKey(left) == ComparisonKey(right);

    /// <summary>
    /// Orders object members recursively for comparison and discovery confirmation.
    /// </summary>
    /// <param name="schema">
    /// The original schema retained for publication and template fingerprints.
    /// </param>
    public static string ComparisonKey(string schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        try
        {
            using var document = JsonDocument.Parse(schema,
                new JsonDocumentOptions { AllowDuplicateProperties = false });
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                Write(writer, document.RootElement);
            }
            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }
        catch (JsonException)
        {
            // Ambiguous or invalid input must still match byte for byte.
            return schema;
        }
    }

    private static void Write(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var member in value.EnumerateObject()
                    .OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(member.Name);
                    Write(writer, member.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                    Write(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}
