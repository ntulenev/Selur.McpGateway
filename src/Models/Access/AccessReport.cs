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
    public static AccessReport Create(
        DirectorySnapshot state,
        DateTimeOffset from,
        DateTimeOffset coverage,
        bool legacy,
        IReadOnlyDictionary<PermissionVersion, AccessUse> usage)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(usage);
        var active = state.Agents.SelectMany(state.Effective)
            .SelectMany(pair => new[] { pair.Assignment.Version,
                pair.Grant.Version }).ToHashSet();
        AccessUse Observed(PermissionVersion version)
        {
            return usage.GetValueOrDefault(version) ?? new(0, null);
        }

        var assignments = state.Assignments.Where(a => !(a.Expires <= state.AsOf))
            .Select(a => new ReviewEntry("Assignment", a.Version!,
                $"{a.Agent.Value}/{a.Role.Value}/{a.Project.Value}",
                a.Expires, active.Contains(a.Version), Observed(a.Version!)));
        var grants = state.Grants.Where(g => !(g.Expires <= state.AsOf))
            .Select(g => new ReviewEntry("Grant", g.Version!,
                $"{g.Role.Value}/{g.Tool.Id.Qualified}",
                g.Expires, active.Contains(g.Version), Observed(g.Version!)));
        return new(state.Revision, from, state.AsOf,
            coverage, legacy, [.. assignments, .. grants]);
    }

    /// <summary>
    /// Restricts the evidence to a distinct set of reviewed permissions.
    /// </summary>
    /// <param name="versions">
    /// The requested version identifiers.
    /// </param>
    public AccessReport Select(ImmutableArray<PermissionVersion> versions)
    {
        if (versions.IsDefaultOrEmpty || versions.Length > PolicyDraft.MAX_EDITS ||
            versions.Distinct().Count() != versions.Length)
            throw new ArgumentException(
                "Select between one and 32 distinct permissions.");
        var selected =
            Entries.Where(row => versions.Contains(row.Version)).ToImmutableArray();
        if (selected.Length != versions.Length)
            throw new ConflictException("Access changed or expired. Refresh the report.");
        return this with { Entries = selected };
    }

    /// <summary>
    /// Creates withdrawals or strictly shorter deadlines for selected versions.
    /// </summary>
    /// <param name="state">
    /// The live directory to validate against.
    /// </param>
    /// <param name="until">
    /// The replacement deadline, or null to remove.
    /// </param>
    public ImmutableArray<PolicyEdit> Edits(
        DirectorySnapshot state,
        DateTimeOffset? until)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Revision != Revision)
            throw new ConflictException("Refresh the access report.");
        var edits = ImmutableArray.CreateBuilder<PolicyEdit>();
        foreach (var row in Entries)
        {
            if (row.Expires <= state.AsOf || until <= state.AsOf || until >= row.Expires)
                throw new ConflictException(
                    "Choose a future deadline earlier than every selected expiry.");
            if (state.Assignments.SingleOrDefault(a =>
                a.Version == row.Version) is { } member)
                edits.Add(new(member with { Expires = until },
                    null, null, [], null, until.HasValue));
            else
            {
                var grant = state.Grants.SingleOrDefault(g => g.Version == row.Version)
                    ?? throw new ConflictException("The selected grant has changed.");
                edits.Add(new(null, grant.Tool.Id, grant.Role, grant.Rules,
                    until, until.HasValue)
                { Origin = grant.Origin });
            }
        }
        return edits.ToImmutable();
    }
}
