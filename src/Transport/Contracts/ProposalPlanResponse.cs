using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a proposal plan.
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
public sealed record ProposalPlanResponse(
    long Revision,
    PolicyPointResponse[] Original,
    PolicyEditResponse[] Edits,
    string Source,
    int? Days,
    DateTimeOffset? Until)
{
    /// <summary>
    /// Maps the proposal plan to the operator API.
    /// </summary>
    /// <param name="item">
    /// The proposal plan to return.
    /// </param>
    public static ProposalPlanResponse From(ProposalPlan item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Revision,
            [.. item.Original.Select(PolicyPointResponse.From)],
            [.. item.Edits.Select(PolicyEditResponse.From)],
            item.Source,
            item.Days,
            item.Until);
    }
}
