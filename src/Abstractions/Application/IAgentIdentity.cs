using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Authenticates gateway clients.
/// </summary>
public interface IAgentIdentity
{
    /// <summary>
    /// Resolves an active agent.
    /// </summary>
    /// <param name="token">
    /// The submitted bearer credential.
    /// </param>
    AgentId? Authenticate(string token);
}
