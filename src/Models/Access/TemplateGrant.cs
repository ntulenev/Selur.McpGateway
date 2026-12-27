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

    /// <summary>
    /// Identifies the exact serialized input contract.
    /// </summary>
    /// <param name="tool">
    /// A registered tool.
    /// </param>
    internal static string Fingerprint(ToolDefinition tool) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(tool.Schema)));

    /// <summary>
    /// Validates the required controls and creates a grant for one local tool.
    /// </summary>
    /// <param name="role">
    /// The local target role.
    /// </param>
    /// <param name="target">
    /// The mapped tool.
    /// </param>
    /// <param name="now">
    /// The time of the destination comparison.
    /// </param>
    public PolicyEdit Resolve(RoleId role, ToolDefinition target, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!target.Supported || SchemaSha256 != Fingerprint(target))
            throw new ConflictException($"Input schema mismatch for {target.Id.Qualified}.");
        if (Review != target.Review || Projection.IsDefault ||
            !Projection.Order(StringComparer.Ordinal).SequenceEqual(target.Projection.Select(f => f.Value).Order(StringComparer.Ordinal)))
            throw new ConflictException($"Approval or output controls differ for {target.Id.Qualified}.");
        if (Expires <= now || Expires is { } end && (end.Offset != TimeSpan.Zero ||
            DateTimeOffset.FromUnixTimeMilliseconds(end.ToUnixTimeMilliseconds()) != end))
            throw new ConflictException("Use an unexpired UTC deadline with millisecond precision.");
        if (Rules.IsDefault || Rules.Any(r => r == null || r.Values.IsDefault ||
            r.Values.Any(v => v == null) || r.Values.Distinct().Count() != r.Values.Length))
            throw new ArgumentException("Supply valid, distinct field values.");
        var grant = new Grant(role, target, Rules.Select(r => new ParameterRule(new(r.Name), r.Values)));
        return new(null, target.Id, role, grant.Rules, Expires, true) { Origin = Tool };
    }
}
