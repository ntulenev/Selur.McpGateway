using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Versioned role file shared by import and export.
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

    /// <summary>
    /// Maps the uploaded file without binding JSON to domain constructors.
    /// </summary>
    internal RoleTemplate ToTemplate()
    {
        if (Grants.Any(grant => grant == null))
            throw new ArgumentException("Supply valid template grants.");
        return new(Version, Role, [.. Grants.Select(grant => grant.ToGrant())]);
    }
}
