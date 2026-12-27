using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a proposal.
/// </summary>
/// <param name="Id">
/// The saved proposal ID.
/// </param>
/// <param name="Version">
/// The optimistic concurrency version.
/// </param>
/// <param name="Title">
/// A short label.
/// </param>
/// <param name="Author">
/// The originating administrator.
/// </param>
/// <param name="Updated">
/// The last edit time.
/// </param>
/// <param name="Plan">
/// The saved targets and intent.
/// </param>
/// <param name="Status">
/// The lifecycle state.
/// </param>
/// <param name="Submission">
/// The frozen comparison pending review.
/// </param>
public sealed record ProposalResponse(
    Guid Id,
    long Version,
    string Title,
    string Author,
    DateTimeOffset Updated,
    ProposalPlanResponse Plan,
    string Status,
    SubmissionResponse? Submission)
{
    /// <summary>
    /// Maps the proposal to the operator API.
    /// </summary>
    /// <param name="item">
    /// The proposal to return.
    /// </param>
    public static ProposalResponse From(Proposal item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Id.Value,
            item.Version,
            item.Title,
            item.Author,
            item.Updated,
            ProposalPlanResponse.From(item.Plan),
            item.Status,
            item.Submission == null ? null : SubmissionResponse.From(item.Submission));
    }
}
