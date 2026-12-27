namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Names a saved proposal.
/// </summary>
/// <param name="Title">
/// The private label.
/// </param>
public sealed record ProposalName(
    string Title);
