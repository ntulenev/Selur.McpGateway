using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of an agent id.
/// </summary>
/// <param name="Value">
/// The validated identifier.
/// </param>
public sealed record AgentIdResponse(
    string Value)
{
    /// <summary>
    /// Maps the agent id to the operator API.
    /// </summary>
    /// <param name="item">
    /// The agent id to return.
    /// </param>
    public static AgentIdResponse From(AgentId item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Value);
    }
}
