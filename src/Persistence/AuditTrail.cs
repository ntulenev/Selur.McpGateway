using System.Collections.Immutable;
using System.Globalization;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Maintains a durable log of authorization decisions and outcomes.
/// </summary>
public sealed class AuditTrail : IAuditTrail
{
    /// <summary>
    /// Uses the gateway database for audit records.
    /// </summary>
    /// <param name="database">
    /// The shared connection factory.
    /// </param>
    /// <param name="clock">
    /// The UTC time source.
    /// </param>
    public AuditTrail(IDatabase database, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc/>
    public void Append(CallRecord entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        Insert(tx, entry);
        tx.Commit();
    }

    /// <inheritdoc/>
    public string? Reserve(CallRecord entry, DispatchIntent intent)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(intent);
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var now = _clock.GetUtcNow();
        var outcome = "Denied";
        string? blocked = null;
        if (intent.Revision != tx.Revision() || intent.Deadline <= now)
        {
            blocked = "Access changed. Check permissions again.";
        }
        else if (intent.Fingerprint != null)
        {
            var match = tx.Query("""
                SELECT id,status FROM approvals
                WHERE fingerprint=$p0 AND status IN ('Approved','Waiting','Rejected') AND expires>$p1
                AND revision=$p2 ORDER BY rowid DESC LIMIT 1
                """, r => (Id: r.GetString(0), Status: r.GetString(1)), intent.Fingerprint,
                now.ToUnixTimeMilliseconds(), intent.Revision).SingleOrDefault();
            switch (match.Status)
            {
                case "Approved":
                    tx.Execute("UPDATE approvals SET status='Consumed',dispatch=$p0 WHERE id=$p1",
                        entry.Correlation, match.Id);
                    break;
                case "Rejected":
                    blocked = "Review rejected.";
                    break;
                default:
                    var id = match.Id ?? entry.Correlation;
                    if (match.Id == null)
                    {
                        var expiry = now.Add(_reviewPeriod);
                        if (intent.Deadline is { } deadline && deadline < expiry)
                        {
                            expiry = deadline;
                        }
                        tx.Execute("""
                            INSERT INTO approvals(id,fingerprint,agent,tool,project,fields,revision,expires,status)
                            VALUES ($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,'Waiting')
                            """, id, intent.Fingerprint, entry.Agent.Value, entry.Tool!.Qualified, intent.Project,
                            intent.Fields, intent.Revision, expiry.ToUnixTimeMilliseconds());
                    }
                    blocked = $"Approval required. Reference {id}. Retry the exact call after approval.";
                    outcome = "Awaiting review";
                    break;
            }
        }
        Insert(tx, blocked == null ? entry : entry with { Allowed = false, Outcome = outcome });
        tx.Commit();
        return blocked;
    }

    private static void Insert(Microsoft.Data.Sqlite.SqliteTransaction tx, CallRecord entry)
    {
        tx.Execute("""
            INSERT INTO calls(started,agent,source,tool,allowed,outcome,duration,correlation)
            VALUES ($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7)
            """, entry.Timestamp.ToString("O", CultureInfo.InvariantCulture), entry.Agent.Value,
            entry.Tool?.Source.Value, entry.Tool?.Name.Value, entry.Allowed, entry.Outcome, entry.Duration.Ticks, entry.Correlation);
    }

    /// <inheritdoc/>
    public void Finish(string correlation, string outcome, TimeSpan duration)
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        if (tx.Execute("""
            UPDATE calls SET outcome=$p1,duration=$p2 WHERE correlation=$p0 AND outcome='Pending'
            """, correlation, outcome, duration.Ticks) != 1)
        {
            throw new InvalidOperationException("Missing pending call.");
        }
        tx.Commit();
    }

    /// <inheritdoc/>
    public ImmutableArray<CallRecord> History()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT * FROM calls ORDER BY id DESC LIMIT $p0", r =>
            new CallRecord(DateTimeOffset.Parse((string)r["started"], CultureInfo.InvariantCulture),
                new((string)r["agent"]), r["source"] is string source
                    ? new ToolId(new(source), new((string)r["tool"])) : null,
                (long)r["allowed"] != 0, (string)r["outcome"], TimeSpan.FromTicks((long)r["duration"]))
            { Correlation = r["correlation"] as string ?? $"legacy-{r["id"]}" }, LIMIT);
    }

    private readonly TimeProvider _clock;
    private static readonly TimeSpan _reviewPeriod = TimeSpan.FromMinutes(10);
    private const int LIMIT = 200;
    private readonly IDatabase _database;
}
