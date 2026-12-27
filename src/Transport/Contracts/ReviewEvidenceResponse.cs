using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Returns the observations behind a published access review.
/// </summary>
/// <param name="DraftId">
/// The draft associated with this selection.
/// </param>
/// <param name="Report">
/// Refreshed observations limited to the selected versions.
/// </param>
/// <param name="Until">
/// The proposed earlier expiry or null for removal.
/// </param>
/// <param name="Alternatives">
/// Other bindings that still cover the same inputs.
/// </param>
public sealed record ReviewEvidenceResponse(
    Guid DraftId,
    AccessReportResponse Report,
    DateTimeOffset? Until,
    string[] Alternatives)
{
    /// <summary>
    /// Maps the review evidence to the operator API.
    /// </summary>
    /// <param name="item">
    /// The review evidence to return.
    /// </param>
    public static ReviewEvidenceResponse From(ReviewEvidence item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.DraftId.Value,
            AccessReportResponse.Map(item.Report),
            item.Until,
            [.. item.Alternatives]);
    }
}
