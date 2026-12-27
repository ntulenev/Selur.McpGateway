using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a proposal comparison.
/// </summary>
/// <param name="Proposal">
/// The saved proposal.
/// </param>
/// <param name="Revision">
/// The live policy revision.
/// </param>
/// <param name="Current">
/// The current values in proposal order.
/// </param>
/// <param name="Conflicts">
/// Targets requiring explicit resolution.
/// </param>
public sealed record ProposalComparisonResponse(
    ProposalResponse Proposal,
    long Revision,
    PolicyPointResponse[] Current,
    string[] Conflicts)
{
    /// <summary>
    /// Maps the proposal comparison to the operator API.
    /// </summary>
    /// <param name="item">
    /// The proposal comparison to return.
    /// </param>
    public static ProposalComparisonResponse From(ProposalComparison item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            ProposalResponse.From(item.Proposal),
            item.Revision,
            [.. item.Current.Select(PolicyPointResponse.From)],
            [.. item.Conflicts]);
    }
}
