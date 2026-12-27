using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a role id.
/// </summary>
/// <param name="Value">
/// The validated identifier.
/// </param>
public sealed record RoleIdResponse(
    string Value)
{
    /// <summary>
    /// Maps the role id to the operator API.
    /// </summary>
    /// <param name="item">
    /// The role id to return.
    /// </param>
    public static RoleIdResponse From(RoleId item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Value);
    }
}
