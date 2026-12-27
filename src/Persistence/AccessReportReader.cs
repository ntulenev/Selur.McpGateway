using System.Collections.Immutable;
using System.Globalization;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Reads attributed access reports and operator changes.
/// </summary>
public sealed class AccessReportReader : IAccessReportReader
{
    /// <summary>
    /// Connects the dependencies for this operation.
    /// </summary>
    /// <param name="clock">
    /// The clock used for the access review window.
    /// </param>
    /// <param name="database">
    /// The shared database and writer lock.
    /// </param>
    public AccessReportReader(
        TimeProvider clock,
        IDatabase database)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(database);
        _clock = clock;
        _database = database;
    }

    /// <inheritdoc/>
    public ImmutableArray<Change> Changes()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT at,actor,action,target,review_evidence " +
            "FROM changes ORDER BY id DESC LIMIT 200",
            r => new Change(DateTimeOffset.Parse((string)r["at"]),
                (string)r["actor"], (string)r["action"],
                (string)r["target"])
            {
                Review = r["review_evidence"] is string json
                    ? PolicyJson.Deserialize<ReviewEvidence>(json) : null
            });
    }

    /// <inheritdoc/>
    public AccessReport AccessReview(int days)
    {
        const int maximumDays = 365;
        if (days is < 1 or > maximumDays)
        {
            throw new ArgumentOutOfRangeException(nameof(days));
        }
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        var state = SnapshotReader.Read(tx, _clock.GetUtcNow());
        var from = state.AsOf.AddDays(-days);
        var coverage = tx.Query("SELECT since FROM attribution_coverage",
            r => DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(0))).Single();
        var rows = tx.Query("""
            WITH identifiers(version,started) AS (
                SELECT assignment_version,started FROM calls
                WHERE allowed=1 AND started BETWEEN $p0 AND $p1
                UNION ALL
                SELECT grant_version,started FROM calls WHERE allowed=1
                AND started BETWEEN $p0 AND $p1
            )
            SELECT version,count(*) AS total,max(started) AS latest
            FROM identifiers GROUP BY version
            """, r => (Version: r["version"] is string key
                ? new PermissionVersion(key) : null,
                Usage: new AccessUse((long)r["total"],
                    DateTimeOffset.Parse((string)r["latest"],
                        CultureInfo.InvariantCulture))),
            from.ToString("O", CultureInfo.InvariantCulture),
            state.AsOf.ToString("O", CultureInfo.InvariantCulture));
        return AccessReport.Create(state, from,
            coverage, rows.Any(r => r.Version == null),
            rows.Where(r => r.Version != null)
                .ToDictionary(r => r.Version!, r => r.Usage));
    }

    private readonly TimeProvider _clock;
    private readonly IDatabase _database;
}
