namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Requests an agent account.
/// </summary>
/// <param name="Agent">
/// The new agent identifier.
/// </param>
public sealed record AgentRequest(
    string Agent);
