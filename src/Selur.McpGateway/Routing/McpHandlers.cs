using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Routing;

/// <summary>
/// Maps authenticated MCP requests to application operations.
/// </summary>
internal static class McpHandlers
{
    /// <summary>
    /// Returns the authorized catalog for the current agent.
    /// </summary>
    /// <param name="context">
    /// The stateless SDK request.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    internal static ValueTask<ListToolsResult> ListAsync(
        RequestContext<ListToolsRequestParams> context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var gateway = context.Services!.GetRequiredService<IGateway>();
        var codec = context.Services!.GetRequiredService<IToolCodec>();
        var tools = gateway.List(Caller(context));
        return ValueTask
            .FromResult(new ListToolsResult { Tools = [.. tools.Select(codec.Encode)] });
    }

    /// <summary>
    /// Delegates call authorization and execution without passing client metadata.
    /// </summary>
    /// <param name="context">
    /// The stateless SDK request.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    internal static async ValueTask<CallToolResult> CallAsync(
        RequestContext<CallToolRequestParams> context,
        CancellationToken cancellationToken)
    {
        var gateway = context.Services!.GetRequiredService<IGateway>();
        var codec = context.Services!.GetRequiredService<IToolCodec>();
        var request = context.Params ??
            throw new ArgumentException("Missing tool request.");
        var response = await gateway.CallAsync(Caller(context),
            request.Name, codec.Parse(request), cancellationToken);
        return new()
        {
            IsError = response.Failed,
            Content = [new TextContentBlock { Text = response.Text }]
        };
    }

    private static AgentId Caller(MessageContext context) =>
        new(context.User?.Identity?.Name ?? throw new UnauthorizedAccessException());
}
