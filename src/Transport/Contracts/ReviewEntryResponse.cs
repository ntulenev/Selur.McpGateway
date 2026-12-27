using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a review entry.
/// </summary>
/// <param name="Kind">
/// The kind of access being reviewed.
/// </param>
/// <param name="Version">
/// The opaque identity of this policy version.
/// </param>
/// <param name="Target">
/// The role and scope of the access.
/// </param>
/// <param name="Expires">
/// The current exclusive deadline.
/// </param>
/// <param name="Effective">
/// Whether this version participates in any effective binding.
/// </param>
/// <param name="Usage">
/// Usage attributed solely to this version.
/// </param>
public sealed record ReviewEntryResponse(
    string Kind,
    string Version,
    string Target,
    DateTimeOffset? Expires,
    bool Effective,
    AccessUseResponse Usage)
{
    /// <summary>
    /// Maps the review entry to the operator API.
    /// </summary>
    /// <param name="item">
    /// The review entry to return.
    /// </param>
    public static ReviewEntryResponse From(ReviewEntry item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Kind,
            item.Version.Value,
            item.Target,
            item.Expires,
            item.Effective,
            AccessUseResponse.From(item.Usage));
    }
}
