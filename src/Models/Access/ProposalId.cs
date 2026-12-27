namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies a saved policy proposal.
/// </summary>
/// <param name="Value">
/// The unique identifier.
/// </param>
public sealed record ProposalId(
    Guid Value);
