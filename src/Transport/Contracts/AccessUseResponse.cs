using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of an access use.
/// </summary>
/// <param name="Count">
/// Number of permitted dispatches in the window.
/// </param>
/// <param name="LastUsed">
/// The most recent reservation, including failed downstream calls.
/// </param>
public sealed record AccessUseResponse(
    long Count,
    DateTimeOffset? LastUsed)
{
    /// <summary>
    /// Maps the access use to the operator API.
    /// </summary>
    /// <param name="item">
    /// The access use to return.
    /// </param>
    public static AccessUseResponse From(AccessUse item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Count,
            item.LastUsed);
    }
}
