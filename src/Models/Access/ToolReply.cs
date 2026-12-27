namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Carries the safe text result of a tool call.
/// </summary>
/// <param name="Text">
/// The text for the client.
/// </param>
/// <param name="Failed">
/// Whether the operation failed.
/// </param>
public sealed record ToolReply(
    string Text,
    bool Failed)
{
    /// <summary>
    /// Indicates that dispatch occurred but the response failed release checks.
    /// </summary>
    public bool Withheld { get; init; }

    /// <summary>
    /// Signals a write without the reviewed final response.
    /// </summary>
    public bool Uncertain { get; init; }
}
