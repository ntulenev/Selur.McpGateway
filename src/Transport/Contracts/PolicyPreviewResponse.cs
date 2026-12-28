using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a policy preview.
/// </summary>
/// <param name="Id">
/// The opaque draft reference.
/// </param>
/// <param name="Changes">
/// The staged policy targets.
/// </param>
/// <param name="Impact">
/// The affected agents, projects and tools.
/// </param>
/// <param name="Approvals">
/// The live approvals invalidated on publication.
/// </param>
/// <param name="Until">
/// The exclusive review deadline.
/// </param>
/// <param name="Checks">
/// The saved policy checks and their results.
/// </param>
/// <param name="Review">
/// The saved standing access comparison, when applicable.
/// </param>
/// <param name="Source">
/// The comparison source reference.
/// </param>
/// <param name="Proposal">
/// The saved version required for publication.
/// </param>
public sealed record PolicyPreviewResponse(
    Guid Id,
    string[] Changes,
    string[] Impact,
    string[] Approvals,
    DateTimeOffset Until,
    SuiteResultResponse[] Checks,
    ReviewEvidenceResponse? Review,
    string Source,
    ProposalReferenceResponse? Proposal)
{
    /// <summary>
    /// Maps the policy preview to the operator API.
    /// </summary>
    /// <param name="item">
    /// The policy preview to return.
    /// </param>
    public static PolicyPreviewResponse From(PolicyPreview item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Id.Value,
            [.. item.Changes],
            [.. item.Impact],
            [.. item.Approvals.Select(id => id.Value.ToString("N"))],
            item.Until,
            [.. item.Checks.Select(SuiteResultResponse.From)],
            item.Review == null ? null : ReviewEvidenceResponse.From(item.Review),
            item.Source,
            item.Proposal == null ? null : ProposalReferenceResponse.From(item.Proposal));
    }
}
