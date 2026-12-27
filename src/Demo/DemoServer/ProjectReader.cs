using System.Text.Json;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Selur.McpGateway.DemoServer;

/// <summary>
/// Provides a single synthetic read operation and counts attempts at the server.
/// </summary>
/// <param name="description">
/// The tool description discovered by Selur.
/// </param>
/// <param name="answer">
/// The synthetic CORE result.
/// </param>
internal sealed class ProjectReader(string description, string answer)
{
    /// <summary>
    /// Lists the common project read contract.
    /// </summary>
    /// <param name="request">
    /// The incoming MCP request.
    /// </param>
    /// <param name="cancellationToken">
    /// The caller's cancellation token.
    /// </param>
    internal ValueTask<ListToolsResult> ListAsync(
        RequestContext<ListToolsRequestParams> request,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(new ListToolsResult
        {
            Tools = [new Tool
            {
                Name = TOOL,
                Description = description,
                InputSchema = JsonSerializer.SerializeToElement(new
                {
                    type = "object",
                    properties = new { project = new { type = "string" } },
                    required = new[] { "project" },
                    additionalProperties = false
                })
            }]
        });

    /// <summary>
    /// Returns a single synthetic fact for a valid project read.
    /// </summary>
    /// <param name="request">
    /// The incoming MCP request.
    /// </param>
    /// <param name="cancellationToken">
    /// The caller's cancellation token.
    /// </param>
    internal ValueTask<CallToolResult> ReadAsync(
        RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        var valid = request.Params is { Name: TOOL, Arguments: { Count: 1 } arguments } &&
            arguments.TryGetValue("project", out var project) &&
                project.ValueKind == JsonValueKind.String &&
            project.GetString() == "CORE";
        return ValueTask.FromResult(new CallToolResult
        {
            IsError = !valid,
            Content = [new TextContentBlock { Text =
                valid ? answer : "Unknown project or tool." }]
        });
    }

    /// <summary>
    /// Counts all tool invocations, including rejected inputs.
    /// </summary>
    internal int Calls => Volatile.Read(ref _calls);

    private int _calls;
    private const string TOOL = "read";
}
