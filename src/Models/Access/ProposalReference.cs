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
    Guid Id,
    long Version);
