using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a source id.
/// </summary>
/// <param name="Value">
/// The validated identifier.
/// </param>
public sealed record SourceIdResponse(
    string Value)
{
    /// <summary>
    /// Maps the source id to the operator API.
    /// </summary>
    /// <param name="item">
    /// The source id to return.
    /// </param>
    public static SourceIdResponse From(SourceId item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Value);
    }
}
