using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a role comparison.
/// </summary>
/// <param name="Baseline">
/// The pinned role.
/// </param>
/// <param name="Revision">
/// The live policy revision.
/// </param>
/// <param name="Current">
/// Whether this version is the latest baseline.
/// </param>
/// <param name="Differences">
/// Observed local deviations.
/// </param>
public sealed record RoleComparisonResponse(
    RoleBaselineResponse Baseline,
    long Revision,
    bool Current,
    RoleDifferenceResponse[] Differences)
{
    /// <summary>
    /// Maps the role comparison to the operator API.
    /// </summary>
    /// <param name="item">
    /// The role comparison to return.
    /// </param>
    public static RoleComparisonResponse From(RoleComparison item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            RoleBaselineResponse.From(item.Baseline),
            item.Revision,
            item.Current,
            [.. item.Differences.Select(RoleDifferenceResponse.From)]);
    }
}
