namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Provides an explicit resolution after inspecting live policy.
/// </summary>
/// <param name="Revision">
/// The reviewed live policy revision.
/// </param>
/// <param name="Apply">
/// The accepted conflicting targets.
/// </param>
/// <param name="Omit">
/// The edits to skip.
/// </param>
public sealed record ProposalResolution(
    long Revision,
    string[]? Apply,
    string[]? Omit);
