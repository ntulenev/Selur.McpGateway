using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a tool id.
/// </summary>
/// <param name="Source">
/// The service that owns this tool.
/// </param>
/// <param name="Name">
/// The local name returned by discovery.
/// </param>
/// <param name="Qualified">
/// The name exposed to agents, unique even across duplicate local names.
/// </param>
public sealed record ToolIdResponse(
    SourceIdResponse Source,
    ToolNameResponse Name,
    string Qualified)
{
    /// <summary>
    /// Maps the tool id to the operator API.
    /// </summary>
    /// <param name="item">
    /// The tool id to return.
    /// </param>
    public static ToolIdResponse From(ToolId item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            SourceIdResponse.From(item.Source),
            ToolNameResponse.From(item.Name),
            item.Qualified);
    }
}
