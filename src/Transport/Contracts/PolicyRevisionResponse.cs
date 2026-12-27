using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a policy revision.
/// </summary>
/// <param name="Revision">
/// The committed revision.
/// </param>
/// <param name="Summary">
/// The actor, timestamp, action and retained review.
/// </param>
/// <param name="Changes">
/// Versioned edits or an empty list for summary-only entries.
/// </param>
public sealed record PolicyRevisionResponse(
    long Revision,
    ChangeResponse Summary,
    PolicyDeltaResponse[] Changes)
{
    /// <summary>
    /// Maps the policy revision to the operator API.
    /// </summary>
    /// <param name="item">
    /// The policy revision to return.
    /// </param>
    public static PolicyRevisionResponse From(PolicyRevision item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Revision,
            ChangeResponse.From(item.Summary),
            [.. item.Changes.Select(PolicyDeltaResponse.From)]);
    }
}
