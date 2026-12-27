namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies the saved version behind an active comparison.
/// </summary>
/// <param name="Id">
/// The saved proposal.
/// </param>
/// <param name="Version">
/// The version compared.
/// </param>
public sealed record ProposalReference(
    ProposalId Id,
    long Version)
{

    /// <summary>
    /// Gets the author whose submitted version requires a peer.
    /// </summary>
    public string? Author { get; init; }
}
