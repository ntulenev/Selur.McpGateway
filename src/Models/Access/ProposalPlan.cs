using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Stores change intent without call inputs or publication authority.
/// </summary>
/// <param name="Revision">
/// The original live revision.
/// </param>
/// <param name="Original">
/// The original target states.
/// </param>
/// <param name="Edits">
/// The requested changes.
/// </param>
/// <param name="Source">
/// The origin of the draft.
/// </param>
/// <param name="Days">
/// The period to refresh for an access review.
/// </param>
/// <param name="Until">
/// The proposed access review deadline.
/// </param>
public sealed record ProposalPlan(
    long Revision,
    ImmutableArray<PolicyPoint> Original,
    ImmutableArray<PolicyEdit> Edits,
    string Source,
    int? Days,
    DateTimeOffset? Until)
{
    /// <summary>
    /// Captures the original directory before a draft is saved.
    /// </summary>
    /// <param name="workspace">
    /// The current directory and registration identities.
    /// </param>
    /// <param name="draft">
    /// The administrator's live comparison.
    /// </param>
    public static ProposalPlan Capture(PolicyWorkspace workspace, PolicyDraft draft)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(draft);
        if (workspace.Directory.Revision != draft.Before.Revision)
            throw new ConflictException("Refresh the comparison before saving.");
        var review = draft.Preview.Review;
        return new(draft.Before.Revision, [.. draft.Edits.Select(workspace.Capture)],
            draft.Edits, draft.Preview.Source,
            review == null ? null : (review.Report.Through - review.Report.From).Days,
            review?.Until);
    }
}
