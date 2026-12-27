using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Exposes policy-controlled tool operations.
/// </summary>
public interface IGateway
{
    /// <summary>
    /// Lists only tools granted to this agent.
    /// </summary>
    /// <param name="agent">
    /// The authenticated caller.
    /// </param>
    ImmutableArray<ToolDefinition> List(AgentId agent);

    /// <summary>
    /// Evaluates current access before dispatch and records the outcome.
    /// </summary>
    /// <param name="agent">
    /// The authenticated account.
    /// </param>
    /// <param name="name">
    /// The untrusted qualified tool name.
    /// </param>
    /// <param name="arguments">
    /// The parsed input, or default on invalid input.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    Task<ToolReply> CallAsync(
        AgentId agent,
        string name,
        ImmutableArray<Argument> arguments,
        CancellationToken cancellationToken);
}
