namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Pairs a server with its local tool name.
/// </summary>
/// <param name="Source">
/// The service that owns this tool.
/// </param>
/// <param name="Name">
/// The local name returned by discovery.
/// </param>
public sealed record ToolId(
    SourceId Source,
    ToolName Name)
{
    /// <summary>
    /// Gets the name exposed to agents, unique even across duplicate local names.
    /// </summary>
    public string Qualified => Source.Value + SEPARATOR + Name.Value;

    private const string SEPARATOR = "__";
}
