using System.Collections.Immutable;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Reads and decides pending operator approvals.
/// </summary>
public sealed class ApprovalStore : IApprovalStore
{
    /// <summary>
    /// Sets up the approval queue and records operator decisions.
    /// </summary>
    /// <param name="database">
    /// Opens the database for approval queries and decision transactions.
    /// </param>
    /// <param name="clock">
    /// Determines which approvals are pending or nearing expiry.
    /// </param>
    /// <param name="actor">
    /// Identifies the operator approving or rejecting a request.
    /// </param>
    public ApprovalStore(
        IDatabase database,
        TimeProvider clock,
        ICurrentOperator actor)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(actor);
        _database = database;
        _clock = clock;
        _actor = actor;
    }

    /// <inheritdoc/>
    public ImmutableArray<Approval> Approvals() => ReadApprovals(false);

    /// <inheritdoc/>
    public ImmutableArray<Approval> ActiveReviews() => ReadApprovals(true);

    /// <inheritdoc/>
    public OperatorAlerts Alerts()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        var now = _clock.GetUtcNow();
        return tx.Query("""
            SELECT count(*) AS pending, count(*) FILTER(WHERE expires<=$p2) AS expiring,
                (SELECT count(*) FROM unresolved) AS open
            FROM approvals WHERE status='Waiting' AND expires>$p0 AND revision=$p1
            """, r => new OperatorAlerts(Convert.ToInt32(r["pending"]),
            Convert.ToInt32(r["expiring"]),
            Convert.ToInt32(r["open"])), now.ToUnixTimeMilliseconds(), tx.Revision(),
            now.Add(OperatorAlerts.Reminder).ToUnixTimeMilliseconds()).Single();
    }

    /// <inheritdoc/>
    public ImmutableArray<Approval> Waiting(bool expiring)
    {
        var deadline = _clock.GetUtcNow().Add(OperatorAlerts.Reminder);
        return [.. ActiveReviews().Where(a => a.Status == "Waiting" &&
            (!expiring || a.Expires <= deadline))
            .OrderBy(a => a.Expires)];
    }

    private ImmutableArray<Approval> ReadApprovals(bool active)
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("""
            SELECT *, CASE WHEN status IN ('Approved','Waiting')
            AND (expires<=$p0 OR revision<>$p1)
                THEN 'Expired' ELSE status END AS current_state
            FROM approvals WHERE $p2=0 OR (revision=$p1 AND expires>$p0
            AND status IN ('Approved','Waiting'))
            ORDER BY rowid DESC LIMIT CASE WHEN $p2=0 THEN 200 ELSE -1 END
            """, r => new Approval(new(Guid.ParseExact((string)r["id"], "N")),
            (string)r["agent"], (string)r["tool"], (string)r["project"],
            (string)r["fields"],
            DateTimeOffset.FromUnixTimeMilliseconds((long)r["expires"]),
            (string)r["current_state"], r["reviewer"] as string, r["reason"] as string),
            _clock.GetUtcNow().ToUnixTimeMilliseconds(), tx.Revision(), active);
    }

    /// <inheritdoc/>
    public void Decide(ApprovalId id, bool approve, string reason)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (reason is not ("Verified" or "Scheduled change"
            or "Outside scope" or "Insufficient evidence"))
        {
            throw new ArgumentException("Select a review reason.");
        }
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        if (tx.Execute("""
            UPDATE approvals SET status=$p0,reviewer=$p1,reason=$p2,decided=$p3
            WHERE id=$p4 AND status='Waiting' AND expires>$p3 AND revision=$p5
            """, approve ? "Approved" : "Rejected", _actor.Name,
            reason, _clock.GetUtcNow().ToUnixTimeMilliseconds(),
            id.Value.ToString("N"), tx.Revision()) != 1)
        {
            throw new ConflictException("This request is no longer waiting.");
        }
        tx.Commit();
    }

    private readonly IDatabase _database;
    private readonly TimeProvider _clock;
    private readonly ICurrentOperator _actor;
}
