using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Preserves exact restrictions from journal entries written before 1.15.7.
/// </summary>
internal sealed class StoredParameterRule : JsonConverter<ParameterRule>
{
    /// <inheritdoc/>
    public override ParameterRule Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        var name = root.GetProperty(nameof(ParameterRule.Name))
            .Deserialize<ParameterName>(options) ?? throw new JsonException();
        var values = root.GetProperty(nameof(ParameterRule.Values))
            .Deserialize<ImmutableArray<string>>(options);
        return ParameterRule.Restore(name, values);
    }

    /// <inheritdoc/>
    public override void Write(
        Utf8JsonWriter writer,
        ParameterRule value,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(value);
        JsonSerializer.Serialize(writer, new { value.Name, value.Values }, options);
    }
}
