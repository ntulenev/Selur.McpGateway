using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a project id.
/// </summary>
/// <param name="Value">
/// The validated identifier.
/// </param>
public sealed record ProjectIdResponse(
    string Value)
{
    /// <summary>
    /// Maps the project id to the operator API.
    /// </summary>
    /// <param name="item">
    /// The project id to return.
    /// </param>
    public static ProjectIdResponse From(ProjectId item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Value);
    }
}
