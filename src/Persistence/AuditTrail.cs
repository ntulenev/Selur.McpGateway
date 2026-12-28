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
    /// <param name="actor">
    /// The authenticated investigator.
    /// </param>
    public AuditTrail(IDatabase database, TimeProvider clock, ICurrentOperator actor)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        _actor = actor ?? throw new ArgumentNullException(nameof(actor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc/>
    public void Append(CallRecord entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        using var writer = _database.Writer.EnterScope();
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
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var now = _clock.GetUtcNow();
        var outcome = "Denied";
        string? blocked = null;
        string? refusal = null;
        string? review = null;
        if (intent.Revision != tx.Revision() || intent.Deadline <= now)
        {
            refusal = "Policy changed or expired";
            blocked = "Access changed. Check permissions again.";
        }
        else if (CheckLimits(tx, entry, now) is { } retry)
        {
            refusal = retry.StartsWith("Service",
                StringComparison.Ordinal) ? "Service capacity" : "Agent quota";
            blocked = retry;
            outcome = "Limited";
        }
        else if (intent.Fingerprint != null)
        {
            var match = tx.Query("""
                SELECT id,status FROM approvals
                WHERE fingerprint=$p0 AND status IN ('Approved',
                'Waiting','Rejected') AND expires>$p1
                AND revision=$p2 ORDER BY rowid DESC LIMIT 1
                """, r => (Id: r.GetString(0), Status: r.GetString(1)),
                intent.Fingerprint,
                now.ToUnixTimeMilliseconds(), intent.Revision).SingleOrDefault();
            review = match.Id ?? entry.Correlation;
            switch (match.Status)
            {
                case "Approved":
                    tx.Execute("UPDATE approvals SET status='Consumed',dispatch=$p0 " +
                        "WHERE id=$p1",
                        entry.Correlation, match.Id);
                    break;
                case "Rejected":
                    refusal = "Review rejected";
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
                            INSERT INTO approvals(id,fingerprint,agent,tool,
                            project,fields,revision,expires,status)
                            VALUES ($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,'Waiting')
                            """, id, intent.Fingerprint,
                            entry.Agent.Value, entry.Tool!.Qualified, intent.Project,
                            intent.Fields, intent.Revision,
                            expiry.ToUnixTimeMilliseconds());
                    }
                    blocked = $"Approval required. Reference {id}." +
                        " Retry the exact call after approval.";
                    outcome = "Awaiting review";
                    refusal = outcome;
                    break;
            }
        }
        Insert(tx, blocked == null ? entry : entry with
        {
            Allowed = false,
            Outcome = outcome,
            Policy = entry.Policy == null ? null :
                entry.Policy with { Reservation = refusal }
        }, review);
        if (blocked == null && intent.RetentionHours > 0)
        {
            tx.Execute("""
                UPDATE calls SET binding_id=(SELECT binding_id
                FROM services WHERE id=$p0),lookup_until=$p1
                WHERE correlation=$p2
                """, entry.Tool!.Source.Value, now.AddHours(intent.RetentionHours)
                    .ToUnixTimeMilliseconds(), entry.Correlation);
        }
        tx.Commit();
        return blocked;
    }

    private static string? CheckLimits(
        Microsoft.Data.Sqlite.SqliteTransaction tx,
        CallRecord entry,
        DateTimeOffset now)
    {
        var busy = tx.Query("""
            SELECT 1 FROM services WHERE id=$p0 AND capacity>0 AND capacity<=
            (SELECT count(*) FROM calls WHERE source=$p0 AND outcome='Pending')
            """, r => r.GetInt32(0), entry.Tool!.Source.Value);
        if (!busy.IsEmpty)
        {
            return "Service busy. Retry in 1 second.";
        }
        var earliest = tx.Query("""
            SELECT min(started) FROM calls WHERE agent=$p0 AND allowed=1 AND started>$p1
            HAVING count(*) >= (SELECT NULLIF(budget,0) FROM agents WHERE id=$p0)
            """, r => r.GetString(0), entry.Agent.Value,
                now.AddMinutes(-1).ToString("O"));
        if (earliest.IsEmpty)
        {
            return null;
        }
        var retry = DateTimeOffset.Parse(earliest[0],
            CultureInfo.InvariantCulture).AddMinutes(1) - now;
        var seconds = Math.Max(1, Math.Ceiling(retry.TotalSeconds));
        return $"Agent budget reached. Retry in {seconds} seconds.";
    }

    private static void Insert(
        Microsoft.Data.Sqlite.SqliteTransaction tx,
        CallRecord entry,
        string? review = null)
    {
        tx.Execute("""
            INSERT INTO calls(started,agent,source,tool,allowed,
            outcome,duration,correlation,review_id,
                policy_revision,policy_reason,policy_role,
                assignment_version,grant_version,reservation)
            VALUES ($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8,$p9,$p10,$p11,$p12,$p13,$p14)
            """, entry.Timestamp.ToString("O", CultureInfo.InvariantCulture),
            entry.Agent.Value,
            entry.Tool?.Source.Value, entry.Tool?.Name.Value,
            entry.Allowed, entry.Outcome,
            entry.Duration.Ticks, entry.Correlation, review,
            entry.Policy?.Revision, entry.Policy?.Reason,
            entry.Policy?.Role, entry.Policy?.AssignmentVersion?.Value,
            entry.Policy?.GrantVersion?.Value, entry.Policy?.Reservation);
    }

    /// <inheritdoc/>
    public void Finish(string correlation, string outcome, TimeSpan duration)
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        if (tx.Execute("""
            UPDATE calls SET outcome=$p1,duration=$p2
            WHERE correlation=$p0 AND outcome='Pending'
            """, correlation, outcome, duration.Ticks) != 1)
        {
            throw new InvalidOperationException("Missing pending call.");
        }
        tx.Commit();
    }

    /// <inheritdoc/>
    public ImmutableArray<CallRecord> History() => Search(null, null);

    /// <inheritdoc/>
    public ImmutableArray<CallRecord> Search(
        long? before,
        string? query,
        bool unresolved = false)
    {
        const int maxQuery = 128;
        if (query?.Length > maxQuery)
        {
            throw new ArgumentException("Query too long.");
        }
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("""
            SELECT * FROM calls WHERE ($p3=0 OR id IN (SELECT id FROM unresolved))
            AND ($p1 IS NULL OR id<$p1) AND ($p2='' OR
            instr(lower(agent),lower($p2)) OR instr(lower(source||'__'||tool),lower($p2))
            OR instr(lower(correlation),lower($p2))) ORDER BY id DESC LIMIT $p0
            """, r =>
            new CallRecord(DateTimeOffset.Parse((string)r["started"],
                CultureInfo.InvariantCulture),
                new((string)r["agent"]), r["source"] is string source
                    ? new ToolId(new(source), new((string)r["tool"])) : null,
                (long)r["allowed"] != 0, (string)r["outcome"],
                TimeSpan.FromTicks((long)r["duration"]))
            {
                Sequence = (long)r["id"],
                Correlation = r["correlation"] as string ?? $"legacy-{r["id"]}"
            }, LIMIT, before, query?.Trim() ?? "", unresolved);
    }

    /// <inheritdoc/>
    public ImmutableArray<ServiceMetric> Metrics()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("""
            SELECT source,count(*) AS total,
            sum(outcome<>'Succeeded') AS failures,avg(duration) AS mean
            FROM calls WHERE allowed=1 AND outcome<>'Pending'
            AND source IS NOT NULL GROUP BY source ORDER BY source
            """, r => new ServiceMetric((string)r["source"],
                (long)r["total"], (long)r["failures"],
                (double)r["mean"] / TimeSpan.TicksPerMillisecond));
    }

    /// <inheritdoc/>
    public int Purge(DateTimeOffset cutoff)
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var rows = tx.Execute("""
            DELETE FROM calls WHERE started<$p0 AND outcome<>'Pending'
            AND id NOT IN (SELECT id FROM unresolved)
            """, cutoff.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        if (rows > 0)
        {
            tx.Execute("UPDATE attribution_coverage SET since=max(since,$p0)",
                cutoff.ToUnixTimeMilliseconds());
        }
        tx.Execute("""
            DELETE FROM approvals WHERE expires<$p0 AND NOT EXISTS
            (SELECT 1 FROM calls WHERE calls.correlation=approvals.dispatch
            OR calls.review_id=approvals.id)
            """, cutoff.ToUnixTimeMilliseconds());
        tx.Execute(
            "DELETE FROM changes WHERE at<$p0 AND id<>(SELECT max(id) FROM changes)",
            cutoff.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        tx.Commit();
        return rows;
    }

    /// <inheritdoc/>
    public Timeline Timeline(string correlation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correlation);
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        var findings =
            tx.Query("SELECT * FROM findings WHERE correlation=$p0 ORDER BY id",
            r => new Finding((string)r["at"], (string)r["actor"],
                (string)r["result"], (string)r["evidence"]), correlation);
        return tx.Query("""
            SELECT c.*,EXISTS(SELECT 1 FROM unresolved u WHERE u.id=c.id) AS investigate,
                   a.id AS reference,a.reviewer,a.reason,a.decided,
                   a.dispatch,d.outcome AS result,
              CASE WHEN a.status IN ('Waiting','Approved')
              AND (a.revision<>$p2 OR a.expires<=$p1)
                   THEN 'Expired' ELSE a.status END AS decision
            FROM calls c
            LEFT JOIN approvals a ON a.id=COALESCE(c.review_id,c.correlation)
            OR a.dispatch=c.correlation
            LEFT JOIN calls d ON d.correlation=a.dispatch
            WHERE c.correlation=$p0
            """, r => new Timeline(correlation, (string)r["started"], (string)r["agent"],
                r["source"] is string source ? source + "__" + r["tool"] : "Unknown tool",
                (string)r["outcome"],
                r["reference"] is string review ? new(Guid.ParseExact(review, "N")) : null,
                r["reviewer"] as string,
                r["decision"] as string,
                r["reason"] is string reason ? new(reason) : null,
                r["decided"] as long?,
                r["dispatch"] as string, r["result"] as string)
        {
            Findings = [.. findings],
            Unresolved = (long)r["investigate"] != 0,
            LookupUntil = r["lookup_until"] as long?,
            Policy = r["policy_revision"] is long revision
                ? new DecisionEvidence(revision,
                    (string)r["policy_reason"], r["policy_role"] as string,
                    r["assignment_version"] is string assignmentKey
                        ? new PermissionVersion(assignmentKey) : null,
                    r["grant_version"] is string grantKey ? new PermissionVersion(
                        grantKey) : null, r["reservation"] as string)
                : null
        },
            correlation, _clock.GetUtcNow().ToUnixTimeMilliseconds(),
            tx.Revision()).SingleOrDefault()
            ?? throw new ConflictException("No retained record for this call.");
    }

    /// <inheritdoc/>
    public void RecordFinding(string correlation, string result, string evidence)
    {
        if (result is not ("Applied" or "Not applied" or "Still unknown") ||
            evidence == null || !System.Text.RegularExpressions.Regex
                .IsMatch(evidence, @"\A[A-Z]{1,12}-[0-9]{1,12}\z"))
        {
            throw new ArgumentException("Supply an effect and a case ID.");
        }
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        if (tx.Execute("""
            INSERT INTO findings(correlation,at,actor,result,evidence)
            SELECT correlation,$p1,$p2,$p3,$p4 FROM unresolved WHERE correlation=$p0
            """, correlation, _clock.GetUtcNow().ToString("O"),
                _actor.Name, result, evidence) != 1)
        {
            throw new ConflictException("The call is already resolved or ineligible.");
        }
        if (result != "Still unknown")
        {
            tx.Execute("UPDATE calls SET resolved=1 WHERE correlation=$p0", correlation);
        }
        tx.Commit();
    }

    /// <inheritdoc/>
    public string LookupBinding(string correlation)
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT binding_id FROM unresolved " +
            "WHERE correlation=$p0 AND lookup_until>$p1",
            r => r.GetString(0), correlation,
            _clock.GetUtcNow().ToUnixTimeMilliseconds()).SingleOrDefault()
            ?? throw new ConflictException("No active lookup window for this dispatch.");
    }

    private readonly ICurrentOperator _actor;

    private readonly TimeProvider _clock;
    private static readonly TimeSpan _reviewPeriod = TimeSpan.FromMinutes(10);
    private const int LIMIT = 200;
    private readonly IDatabase _database;
}
