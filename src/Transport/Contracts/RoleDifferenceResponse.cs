using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a role difference.
/// </summary>
/// <param name="Kind">
/// The classification relative to the baseline.
/// </param>
/// <param name="Expected">
/// The pinned grant, if present.
/// </param>
/// <param name="Observed">
/// The live grant or removal.
/// </param>
/// <param name="Review">
/// The current approval setting if registered.
/// </param>
/// <param name="Projection">
/// The current output fields.
/// </param>
/// <param name="Revision">
/// The latest explicit change to this grant or control.
/// </param>
/// <param name="Actor">
/// The retained author of the change, if available.
/// </param>
/// <param name="Exception">
/// The exception matching this baseline and the observed grant.
/// </param>
/// <param name="CanCorrect">
/// Whether the difference permits an explicit tested correction.
/// </param>
public sealed record RoleDifferenceResponse(
    string Kind,
    BaselineEntryResponse? Expected,
    PolicyPointResponse Observed,
    bool? Review,
    string[] Projection,
    long Revision,
    string? Actor,
    DriftExceptionResponse? Exception,
    bool CanCorrect)
{
    /// <summary>
    /// Maps the role difference to the operator API.
    /// </summary>
    /// <param name="item">
    /// The role difference to return.
    /// </param>
    public static RoleDifferenceResponse From(RoleDifference item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Kind,
            item.Expected == null ? null : BaselineEntryResponse.From(item.Expected),
            PolicyPointResponse.From(item.Observed),
            item.Review,
            [.. item.Projection],
            item.Revision,
            item.Actor,
            item.Exception == null ? null : DriftExceptionResponse.From(item.Exception),
            item.CanCorrect);
    }
}
