using System.Collections.Immutable;

using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes the effective access differences of a specific draft.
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
public sealed record PolicyPreview(
    DraftId Id,
    string[] Changes,
    string[] Impact,
    ImmutableArray<ApprovalId> Approvals,
    DateTimeOffset Until)
{

    /// <summary>
    /// Gets the saved policy checks and their results.
    /// </summary>
    public ImmutableArray<SuiteResult> Checks { get; init; } = [];

    /// <summary>
    /// Gets the saved standing access comparison, when applicable.
    /// </summary>
    public ReviewEvidence? Review { get; init; }

    /// <summary>
    /// Gets the comparison source reference.
    /// </summary>
    public string Source { get; init; } = "Draft";

    /// <summary>
    /// Gets the saved version required for publication.
    /// </summary>
    public ProposalReference? Proposal { get; init; }
}
