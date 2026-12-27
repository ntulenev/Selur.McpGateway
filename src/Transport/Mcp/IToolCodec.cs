using System.Collections.Immutable;

using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;

using Argument = Selur.McpGateway.Models.Access.Argument;

namespace Selur.McpGateway.Transport.Mcp;

/// <summary>
/// Converts MCP wire data at the gateway boundary.
/// </summary>
public interface IToolCodec
{
    /// <summary>
    /// Validates a tool description before storage.
    /// </summary>
    /// <param name="source">
    /// The advertising service.
    /// </param>
    /// <param name="tool">
    /// The protocol definition.
    /// </param>
    /// <param name="key">
    /// The credential to exclude.
    /// </param>
    ToolDefinition Decode(SourceId source, Tool tool, ServiceKey key);

    /// <summary>
    /// Parses a flat scalar input or returns an invalid snapshot.
    /// </summary>
    /// <param name="request">
    /// The inbound request.
    /// </param>
    ImmutableArray<Argument> Parse(CallToolRequestParams request);

    /// <summary>
    /// Exports the qualified name and original schema.
    /// </summary>
    /// <param name="tool">
    /// The approved tool.
    /// </param>
    Tool Encode(ToolDefinition tool);

    /// <summary>
    /// Constructs a fresh request containing only approved arguments.
    /// </summary>
    /// <param name="name">
    /// The local tool name.
    /// </param>
    /// <param name="arguments">
    /// The authorized fields.
    /// </param>
    CallToolRequestParams Request(ToolName name, ImmutableArray<Argument> arguments);

    /// <summary>
    /// Projects a successful result without exposing credentials.
    /// </summary>
    /// <param name="result">
    /// The downstream response.
    /// </param>
    /// <param name="key">
    /// The service credential.
    /// </param>
    /// <param name="projection">
    /// The exact fields permitted in structured responses.
    /// </param>
    ToolReply Reply(
        CallToolResult result,
        ServiceKey key,
        ImmutableArray<ParameterName> projection);
}
