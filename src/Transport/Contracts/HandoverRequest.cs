namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Requests a short overlap for an existing agent.
/// </summary>
/// <param name="Until">
/// The exclusive expiry of the current credential.
/// </param>
public sealed record HandoverRequest(
    DateTimeOffset Until);
