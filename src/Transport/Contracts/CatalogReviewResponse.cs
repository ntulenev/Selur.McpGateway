using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a catalog review.
/// </summary>
/// <param name="Confirmation">
/// A fingerprint of the compared definitions and local versions.
/// </param>
/// <param name="Revision">
/// The registry revision.
/// </param>
/// <param name="Changes">
/// The changes to published definitions.
/// </param>
/// <param name="Examples">
/// Affected synthetic test references.
/// </param>
public sealed record CatalogReviewResponse(
    string Confirmation,
    long Revision,
    CatalogChangeResponse[] Changes,
    string[] Examples)
{
    /// <summary>
    /// Maps the catalog review to the operator API.
    /// </summary>
    /// <param name="item">
    /// The catalog review to return.
    /// </param>
    public static CatalogReviewResponse From(CatalogReview item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Confirmation,
            item.Revision,
            [.. item.Changes.Select(CatalogChangeResponse.From)],
            [.. item.Examples]);
    }
}
