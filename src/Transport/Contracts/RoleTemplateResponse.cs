using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a role template.
/// </summary>
/// <param name="Version">
/// The file format version.
/// </param>
/// <param name="Role">
/// The original role name.
/// </param>
/// <param name="Grants">
/// The selected MCP permissions.
/// </param>
public sealed record RoleTemplateResponse(
    int Version,
    string Role,
    TemplateGrantResponse[] Grants)
{
    /// <summary>
    /// Maps the role template to the operator API.
    /// </summary>
    /// <param name="item">
    /// The role template to return.
    /// </param>
    public static RoleTemplateResponse From(RoleTemplate item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Version,
            item.Role,
            [.. item.Grants.Select(TemplateGrantResponse.From)]);
    }
}
