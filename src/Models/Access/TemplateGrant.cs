using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Captures a portable grant without server metadata or membership.
/// </summary>
/// <param name="Tool">
/// The qualified MCP name.
/// </param>
/// <param name="SchemaSha256">
/// The exact input schema fingerprint.
/// </param>
/// <param name="Review">
/// The required human approval setting.
/// </param>
/// <param name="Projection">
/// The required output fields.
/// </param>
/// <param name="Rules">
/// The permitted input fields.
/// </param>
/// <param name="Expires">
/// The UTC permission deadline.
/// </param>
public sealed record TemplateGrant(
    string Tool,
    string SchemaSha256,
    bool Review,
    ImmutableArray<string> Projection,
    ImmutableArray<TemplateField> Rules,
    DateTimeOffset? Expires)
{

    /// <summary>
    /// Captures only the portable grant and its required controls.
    /// </summary>
    /// <param name="grant">
    /// An existing grant.
    /// </param>
    public static TemplateGrant Capture(Grant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        var tool = grant.Tool;
        return new(tool.Id.Qualified, Fingerprint(tool), tool.Review,
            [.. tool.Projection.Select(f => f.Value)], [.. grant.Rules.Select(r => new TemplateField(r.Name.Value, r.Values))],
            grant.Expires?.ToUniversalTime());
    }

    private static string Fingerprint(ToolDefinition tool) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(tool.Schema)));
}
