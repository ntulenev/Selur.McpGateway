using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a template grant.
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
public sealed record TemplateGrantResponse(
    string Tool,
    string SchemaSha256,
    bool Review,
    string[] Projection,
    TemplateFieldResponse[] Rules,
    DateTimeOffset? Expires)
{
    /// <summary>
    /// Maps the template grant to the operator API.
    /// </summary>
    /// <param name="item">
    /// The template grant to return.
    /// </param>
    public static TemplateGrantResponse From(TemplateGrant item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Tool,
            item.SchemaSha256,
            item.Review,
            [.. item.Projection],
            [.. item.Rules.Select(TemplateFieldResponse.From)],
            item.Expires);
    }

    /// <summary>
    /// Copies the declared controls and exact field restrictions into the template.
    /// </summary>
    internal TemplateGrant ToGrant()
    {
        if (Projection.Any(field => field == null) ||
            Rules.Any(rule => rule == null || rule.Values.Any(value => value == null)))
            throw new ArgumentException("Supply valid fields and values.");

        return new(Tool, SchemaSha256, Review, [.. Projection],
            [.. Rules.Select(rule => new TemplateField(rule.Name, [.. rule.Values]))],
            Expires);
    }
}
