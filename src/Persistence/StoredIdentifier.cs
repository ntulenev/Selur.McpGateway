using System.Text.Json;
using System.Text.Json.Serialization;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Keeps a typed policy identifier compatible with previously stored strings.
/// </summary>
/// <param name="read">
/// Constructs a validated identifier.
/// </param>
/// <param name="write">
/// Extracts its original spelling.
/// </param>
internal sealed class StoredIdentifier<T>(Func<string, T> read, Func<T, string> write)
    : JsonConverter<T> where T : class
{
    /// <inheritdoc/>
    public override T Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options) =>
        read(reader.GetString() ?? throw new JsonException("Missing identifier."));

    /// <inheritdoc/>
    public override void Write(
        Utf8JsonWriter writer,
        T value,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(write(value));
    }
}
