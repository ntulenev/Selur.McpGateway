using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Persists private proposals independently of the live policy revision.
/// </summary>
public interface IProposalStore
{

    /// <summary>
    /// Lists the current administrator's saved proposals.
    /// </summary>
    ImmutableArray<Proposal> Proposals();

    /// <summary>
    /// Renames a proposal if the version still matches.
    /// </summary>
    /// <param name="id">
    /// The saved work item.
    /// </param>
    /// <param name="version">
    /// The expected proposal version.
    /// </param>
    /// <param name="title">
    /// The new label.
    /// </param>
    Proposal Rename(ProposalId id, long version, string title);

    /// <summary>
    /// Deletes one private version.
    /// </summary>
    /// <param name="id">
    /// The saved work item.
    /// </param>
    /// <param name="version">
    /// The expected proposal version.
    /// </param>
    void Discard(ProposalId id, long version);

    /// <summary>
    /// Saves the specified proposal for the acting administrator.
    /// </summary>
    /// <param name="title">
    /// The private label.
    /// </param>
    /// <param name="plan">
    /// The saved policy changes.
    /// </param>
    Proposal Save(string title, ProposalPlan plan);

    /// <summary>
    /// Lists pending changes by other named administrators.
    /// </summary>
    ImmutableArray<Proposal> Inbox();

    /// <summary>
    /// Requests peer review for an exact version.
    /// </summary>
    /// <param name="id">
    /// The proposal identifier.
    /// </param>
    /// <param name="version">
    /// The expected proposal version.
    /// </param>
    /// <param name="submission">
    /// The comparison for review.
    /// </param>
    void Submit(ProposalId id, long version, Submission submission);

    /// <summary>
    /// Withdraws, returns or declines a pending change.
    /// </summary>
    /// <param name="id">
    /// The proposal identifier.
    /// </param>
    /// <param name="version">
    /// The expected proposal version.
    /// </param>
    /// <param name="action">
    /// The requested transition.
    /// </param>
    void Respond(ProposalId id, long version, string action);
}
