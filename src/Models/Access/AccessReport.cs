using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Reports observed use without inferring access from similar roles or names.
/// </summary>
/// <param name="Revision">
/// The reviewed policy revision.
/// </param>
/// <param name="From">
/// The beginning of the reporting period.
/// </param>
/// <param name="Through">
/// The last included instant.
/// </param>
/// <param name="CoverageSince">
/// The earliest reliable time after upgrades and retention.
/// </param>
/// <param name="HasUnattributed">
/// Whether legacy permitted calls lack either policy identifier.
/// </param>
/// <param name="Entries">
/// Each current membership and permission, including inactive bindings.
/// </param>
public sealed record AccessReport(
    long Revision,
    DateTimeOffset From,
    DateTimeOffset Through,
    DateTimeOffset CoverageSince,
    bool HasUnattributed,
    ImmutableArray<ReviewEntry> Entries)
{
    /// <summary>
    /// Indicates that the requested period has full attribution coverage.
    /// </summary>
    public bool Complete => From >= CoverageSince && !HasUnattributed;

    /// <summary>
    /// Joins observed dispatches to active versions from one snapshot.
    /// </summary>
    /// <param name="state">
    /// The directory at the observation time.
    /// </param>
    /// <param name="from">
    /// The first instant included.
    /// </param>
    /// <param name="coverage">
    /// The earliest reliable attribution time.
    /// </param>
    /// <param name="legacy">
    /// Whether permitted calls have incomplete attribution.
    /// </param>
    /// <param name="usage">
    /// The counts by unique policy version.
    /// </param>
    public static AccessReport Create(DirectorySnapshot state, DateTimeOffset from, DateTimeOffset coverage,
        bool legacy, IReadOnlyDictionary<string, AccessUse> usage)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(usage);
        var active = state.Agents.SelectMany(state.Effective)
            .SelectMany(pair => new[] { pair.Assignment.Version, pair.Grant.Version }).ToHashSet();
        AccessUse Observed(string version) => usage.GetValueOrDefault(version) ?? new(0, null);
        var assignments = state.Assignments.Where(a => !(a.Expires <= state.AsOf))
            .Select(a => new ReviewEntry("Assignment", a.Version!, $"{a.Agent.Value}/{a.Role.Value}/{a.Project.Value}",
                a.Expires, active.Contains(a.Version), Observed(a.Version!)));
        var grants = state.Grants.Where(g => !(g.Expires <= state.AsOf))
            .Select(g => new ReviewEntry("Grant", g.Version!, $"{g.Role.Value}/{g.Tool.Id.Qualified}",
                g.Expires, active.Contains(g.Version), Observed(g.Version!)));
        return new(state.Revision, from, state.AsOf, coverage, legacy, [.. assignments, .. grants]);
    }
}
