namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes the exact remote definitions and local impact reviewed by an administrator.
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
public sealed record CatalogReview(
    string Confirmation,
    long Revision,
    CatalogChange[] Changes,
    string[] Examples);
