using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a catalog status.
/// </summary>
/// <param name="Minutes">
/// The polling interval or zero when disabled.
/// </param>
/// <param name="Attempted">
/// The last attempted check in Unix milliseconds.
/// </param>
/// <param name="Succeeded">
/// The last successful check in Unix milliseconds.
/// </param>
/// <param name="Failed">
/// Whether the last attempt failed.
/// </param>
/// <param name="Changes">
/// The last observed differences.
/// </param>
/// <param name="Revision">
/// The local revision used for the last comparison.
/// </param>
public sealed record CatalogStatusResponse(
    int Minutes,
    long? Attempted,
    long? Succeeded,
    bool Failed,
    CatalogChangeResponse[] Changes,
    long? Revision)
{
    /// <summary>
    /// Maps the catalog status to the operator API.
    /// </summary>
    /// <param name="item">
    /// The catalog status to return.
    /// </param>
    public static CatalogStatusResponse From(CatalogStatus item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Minutes,
            item.Attempted,
            item.Succeeded,
            item.Failed,
            [.. item.Changes.Select(CatalogChangeResponse.From)],
            item.Revision);
    }
}
