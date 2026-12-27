using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a catalog change.
/// </summary>
/// <param name="Tool">
/// The source qualified name.
/// </param>
/// <param name="Change">
/// The catalog difference.
/// </param>
/// <param name="Roles">
/// Roles whose grants would be removed.
/// </param>
public sealed record CatalogChangeResponse(
    string Tool,
    string Change,
    string[] Roles)
{
    /// <summary>
    /// Maps the catalog change to the operator API.
    /// </summary>
    /// <param name="item">
    /// The catalog change to return.
    /// </param>
    public static CatalogChangeResponse From(CatalogChange item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Tool,
            item.Change,
            [.. item.Roles]);
    }
}
