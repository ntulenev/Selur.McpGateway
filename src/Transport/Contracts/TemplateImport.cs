using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Selects portable grants for comparison on the current host.
/// </summary>
/// <param name="Template">
/// The untrusted local JSON file.
/// </param>
/// <param name="Role">
/// The local role name.
/// </param>
/// <param name="Sources">
/// The explicit source mappings.
/// </param>
/// <param name="Selected">
/// The selected original names.
/// </param>
public sealed record TemplateImport(
    JsonElement Template,
    string Role,
    SourceMappingRequest[] Sources,
    string[] Selected)
{

    /// <summary>
    /// Reads the exact file format without optional or unknown controls.
    /// </summary>
    public RoleTemplate Read() => ReadFile(Template).ToTemplate();

    /// <summary>
    /// Reads the original file before a browser can discard duplicate properties.
    /// </summary>
    /// <param name="input">
    /// The unmodified JSON document from the operator.
    /// </param>
    public static RoleTemplateResponse ReadFile(JsonElement input)
    {
        try
        {
            if (input.ValueKind == JsonValueKind.Object &&
                input.Deserialize<RoleTemplateResponse>(_format) is { } file)
                return file;
        }
        catch (JsonException error)
        {
            throw new ArgumentException("Check the role file.", error);
        }
        throw new ArgumentException("Supply a role file.");
    }

    /// <summary>
    /// Resolves the supplied source aliases for validation by the editor.
    /// </summary>
    public ImmutableArray<SourceMapping> Mappings() =>
        [.. (Sources ?? []).Select(source => source == null
            ? throw new ArgumentException("Supply a source mapping.")
            : new SourceMapping(source.From, source.To))];

    private static readonly JsonSerializerOptions _format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
}
