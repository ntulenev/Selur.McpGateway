using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Exchanges discovery and call messages with MCP services.
/// </summary>
public interface IToolServer
{
    /// <summary>
    /// Discovers tools using the proposed credential.
    /// </summary>
    /// <param name="service">
    /// The downstream server.
    /// </param>
    /// <param name="key">
    /// The server credential.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    Task<ImmutableArray<ToolDefinition>> DiscoverAsync(
        Service service,
        ServiceKey key,
        CancellationToken cancellationToken);

    /// <summary>
    /// Calls a tool on a registered server.
    /// </summary>
    /// <param name="service">
    /// The downstream server.
    /// </param>
    /// <param name="key">
    /// The server credential.
    /// </param>
    /// <param name="tool">
    /// The tool definition including its approved response fields.
    /// </param>
    /// <param name="arguments">
    /// The authorized argument set.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    /// <param name="correlation">
    /// The persisted attempt identifier.
    /// </param>
    Task<ToolReply> InvokeAsync(
        Service service,
        ServiceKey key,
        ToolDefinition tool,
        ImmutableArray<Argument> arguments,
        string correlation,
        CancellationToken cancellationToken);

    /// <summary>
    /// Checks a known REST operation without dispatching it again.
    /// </summary>
    /// <param name="service">
    /// The exact destination.
    /// </param>
    /// <param name="key">
    /// The destination credential.
    /// </param>
    /// <param name="correlation">
    /// The operation reference.
    /// </param>
    /// <param name="token">
    /// Signals caller cancellation.
    /// </param>
    Task<FindingOutcome> LookupAsync(
        Service service,
        ServiceKey key,
        string correlation,
        CancellationToken token);
}
