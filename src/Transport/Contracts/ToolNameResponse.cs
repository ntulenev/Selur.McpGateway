using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a tool name.
/// </summary>
/// <param name="Value">
/// The validated identifier.
/// </param>
public sealed record ToolNameResponse(
    string Value)
{
    /// <summary>
    /// Maps the tool name to the operator API.
    /// </summary>
    /// <param name="item">
    /// The tool name to return.
    /// </param>
    public static ToolNameResponse From(ToolName item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Value);
    }
}
