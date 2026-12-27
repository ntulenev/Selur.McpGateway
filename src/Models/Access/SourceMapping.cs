namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Maps a portable source to a registered MCP service.
/// </summary>
/// <param name="From">
/// The source prefix in the file.
/// </param>
/// <param name="To">
/// The local service prefix.
/// </param>
public sealed record SourceMapping(
    string From,
    string To);
