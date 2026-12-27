using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Lists drift for one pinned version at one live policy revision.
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
public sealed record RoleComparison(
    RoleBaseline Baseline,
    long Revision,
    bool Current,
    ImmutableArray<RoleDifference> Differences);
