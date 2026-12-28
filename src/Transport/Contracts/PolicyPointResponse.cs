using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a policy point.
/// </summary>
/// <param name="Edit">
/// An edit that would produce this value.
/// </param>
/// <param name="Registration">
/// The agent or catalog entry identity.
/// </param>
/// <param name="Version">
/// The matched assignment, grant or review control version.
/// </param>
/// <param name="Generation">
/// The last explicit edit, including removal.
/// </param>
/// <param name="Controls">
/// The version of the tool controls affecting this permission.
/// </param>
public sealed record PolicyPointResponse(
    PolicyEditResponse Edit,
    string? Registration,
    string? Version,
    long Generation,
    string? Controls)
{
    /// <summary>
    /// Maps the policy point to the operator API.
    /// </summary>
    /// <param name="item">
    /// The policy point to return.
    /// </param>
    public static PolicyPointResponse From(PolicyPoint item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            PolicyEditResponse.From(item.Edit),
            item.Registration?.Value,
            item.Version?.Value,
            item.Generation,
            item.Controls?.Value)
        {
            TrustedText = item.TrustedText,
            Projection = item.Projection?.Select(field => field.Value).ToArray()
        };
    }

    /// <summary>
    /// Gets recorded output fields, or null when no projection was captured.
    /// </summary>
    public string[]? Projection { get; init; }

    /// <summary>
    /// Gets whether output uses trusted text, or null if the mode was not recorded.
    /// </summary>
    public bool? TrustedText { get; init; }
}
