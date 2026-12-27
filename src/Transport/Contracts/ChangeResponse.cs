using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a change.
/// </summary>
/// <param name="At">
/// The change time.
/// </param>
/// <param name="Actor">
/// The operator name.
/// </param>
/// <param name="Action">
/// The controlled operation.
/// </param>
/// <param name="Target">
/// The affected identifier.
/// </param>
/// <param name="Review">
/// The evidence attached to an access review publication.
/// </param>
public sealed record ChangeResponse(
    DateTimeOffset At,
    string Actor,
    string Action,
    string Target,
    ReviewEvidenceResponse? Review)
{
    /// <summary>
    /// Maps the change to the operator API.
    /// </summary>
    /// <param name="item">
    /// The change to return.
    /// </param>
    public static ChangeResponse From(Change item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.At,
            item.Actor,
            item.Action,
            item.Target,
            item.Review == null ? null : ReviewEvidenceResponse.From(item.Review));
    }
}
