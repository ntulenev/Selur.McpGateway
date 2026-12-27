using System.Collections.Immutable;
using System.Text.Json;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Maintains bounded proposals outside the live policy change log.
/// </summary>
public sealed class ProposalStore : IProposalStore
{
    /// <summary>
    /// Creates the proposal store.
    /// </summary>
    /// <param name="database">
    /// The shared gateway database.
    /// </param>
    /// <param name="actor">
    /// The authenticated administrator.
    /// </param>
    /// <param name="clock">
    /// The proposal retention clock.
    /// </param>
    public ProposalStore(IDatabase database, ICurrentOperator actor, TimeProvider clock)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _actor = actor ?? throw new ArgumentNullException(nameof(actor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc/>
    public ImmutableArray<Proposal> Proposals() => Write((tx, owner, _) =>
        tx.Query("SELECT * FROM proposals WHERE owner=$p0 ORDER BY updated DESC,id",
            Read, owner));

    /// <inheritdoc/>
    public Proposal Save(string title, ProposalPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        const int capacity = 40;
        return Write((tx, owner, now) =>
        {
            if (tx.Revision() != plan.Revision)
                throw new ConflictException("The policy has changed. Compare again.");
            if (tx.Query("SELECT count(*) FROM proposals WHERE owner=$p0",
                r => r.GetInt64(0), owner).Single() >= capacity)
                throw new ConflictException("Discard a proposal before saving another.");
            var id = new ProposalId(Guid.NewGuid());
            tx.Execute("""
                INSERT INTO proposals(id,owner,author,title,version,updated,plan)
                VALUES ($p0,$p1,$p2,$p3,1,$p4,$p5)
                """, id.Value.ToString("N"), owner, _actor.Name,
                    title, now, PolicyJson.Serialize(plan));
            return Find(tx, owner, id, 1);
        });
    }

    /// <inheritdoc/>
    public Proposal Rename(
        ProposalId id,
        long version,
        string title) => Write((tx, owner, now) =>
    {
        _ = Find(tx, owner, id, version);
        tx.Execute(
            "UPDATE proposals SET title=$p1,version=version+1,updated=$p2 WHERE id=$p0",
            id.Value.ToString("N"), title, now);
        return Find(tx, owner, id, version + 1);
    });

    /// <inheritdoc/>
    public void Discard(ProposalId id, long version) => Write((tx, owner, _) =>
    {
        Find(tx, owner, id, version);
        return tx.Execute("DELETE FROM proposals WHERE id=$p0", id.Value.ToString("N"));
    });

    /// <summary>
    /// Consumes the exact saved version atomically with the policy publication.
    /// </summary>
    /// <param name="tx">
    /// The publishing transaction.
    /// </param>
    /// <param name="actor">
    /// The current operator.
    /// </param>
    /// <param name="reference">
    /// The compared proposal.
    /// </param>
    /// <param name="preview">
    /// The comparison accepted for publication.
    /// </param>
    /// <param name="now">
    /// The publication time.
    /// </param>
    internal static void Consume(
        SqliteTransaction tx,
        ICurrentOperator actor,
        ProposalReference reference,
        PolicyPreview preview,
        DateTimeOffset now)
    {
        if (reference.Author != null)
        {
            var pending = tx.Query("""
                SELECT p.* FROM proposals p JOIN operators a
                ON a.registration=p.owner AND a.id=p.author
                JOIN operators b ON b.registration=$p2 AND b.id=$p3
                WHERE p.id=$p0 AND p.version=$p1 AND p.status='Submitted'
                AND a.registration<>b.registration
                AND a.permission=$p4 AND b.permission=$p4 AND p.author=$p5
                """, Read, reference.Id.Value.ToString("N"),
                reference.Version, actor.Registration, actor.Name,
                OperatorAccount.ADMIN, reference.Author).SingleOrDefault();
            var basis = pending?.Submission ??
                throw new ConflictException("Request or reviewer no longer available.");
            basis.Verify(tx.Revision(), preview, now);
            tx.Execute("DELETE FROM proposals WHERE id=$p0",
                reference.Id.Value.ToString("N"));
            return;
        }
        if (tx.Execute("""
            DELETE FROM proposals WHERE id=$p0 AND version=$p1 AND owner=$p2
            AND updated>$p3 AND status<>'Submitted'
            """, reference.Id.Value.ToString("N"), reference.Version, actor.Registration,
            now.AddDays(-RETENTION_DAYS).ToUnixTimeMilliseconds()) != 1)
            throw new ConflictException("The saved proposal changed or expired.");
    }

    /// <inheritdoc/>
    public ImmutableArray<Proposal> Inbox() => Write((tx, owner, _) =>
        tx.Query("SELECT * FROM proposals WHERE status='Submitted' " +
            "AND owner<>$p0 ORDER BY updated,id",
            Read, owner));

    /// <inheritdoc/>
    public void Submit(
        ProposalId id,
        long version,
        Submission submission) => Write((tx, owner, now) =>
    {
        var item = Find(tx, owner, id, version);
        if (submission.Revision != tx.Revision() ||
            submission.Until.ToUnixTimeMilliseconds() <= now)
            throw new ConflictException("Refresh the proposal before submitting.");
        return Transition(tx, item, "Submitted", now, submission);
    });

    /// <inheritdoc/>
    public void Respond(
        ProposalId id,
        long version,
        string action) => Write((tx, owner, now) =>
    {
        var item = tx.Query(
            "SELECT * FROM proposals WHERE id=$p0 AND version=$p1 AND status='Submitted'",
            Read, id.Value.ToString("N"), version).SingleOrDefault() ??
                throw new ConflictException("Refresh the request list.");
        var owns = tx.Query("SELECT owner FROM proposals WHERE id=$p0",
            r => r.GetString(0), id.Value.ToString("N")).Single() == owner;
        return Transition(tx, item, item.Respond(action, owns), now, null);
    });

    private int Transition(
        SqliteTransaction tx,
        Proposal item,
        string status,
        long now,
        Submission? submission)
    {
        var id = item.Id.Value.ToString("N");
        tx.Execute("UPDATE proposals SET status=$p1,version=version+1," +
            "updated=$p2,submission=$p3 WHERE id=$p0",
            id, status, now,
            submission == null ? null : JsonSerializer.Serialize(submission));
        tx.Execute("DELETE FROM proposal_activity WHERE at<=$p0",
            DateTimeOffset.FromUnixTimeMilliseconds(now)
                .AddDays(-RETENTION_DAYS).ToUnixTimeMilliseconds());
        return tx.Execute("""
            INSERT INTO proposal_activity(proposal,version,author,actor,action,at)
            VALUES ($p0,$p1,$p2,$p3,$p4,$p5)
            """, id, item.Version + 1, item.Author, _actor.Name, status, now);
    }

    private static Proposal Find(
        SqliteTransaction tx,
        string owner,
        ProposalId id,
        long version) =>
        tx.Query("SELECT * FROM proposals WHERE owner=$p0 AND id=$p1 " +
            "AND version=$p2 AND status<>'Submitted'",
            Read,
            owner, id.Value.ToString("N"), version).SingleOrDefault()
            ?? throw new ConflictException(
                "The proposal is unavailable. Refresh your list.");

    private static Proposal Read(SqliteDataReader r) =>
        new(new(Guid.Parse((string)r["id"])), (long)r["version"],
        (string)r["title"], (string)r["author"],
        DateTimeOffset.FromUnixTimeMilliseconds((long)r["updated"]),
        PolicyJson.Deserialize<ProposalPlan>((string)r["plan"]))
        {
            Status = (string)r["status"],
            Submission = r["submission"] is string json
            ? JsonSerializer.Deserialize<Submission>(json) : null
        };

    private T Write<T>(Func<SqliteTransaction, string, long, T> action)
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var now = _clock.GetUtcNow();
        var owner = _actor.Registration ??
            throw new ConflictException("Use a named administrator account.");
        if (!tx.Query(
            "SELECT id FROM operators WHERE registration=$p0 AND permission=$p1",
            r => r.GetString(0), owner, OperatorAccount.ADMIN).Contains(_actor.Name))
            throw new ConflictException("Operator access has changed.");
        tx.Execute("DELETE FROM proposals WHERE updated<=$p0",
            now.AddDays(-RETENTION_DAYS).ToUnixTimeMilliseconds());
        var result = action(tx, owner, now.ToUnixTimeMilliseconds());
        tx.Commit();
        return result;
    }

    private const int RETENTION_DAYS = 30;
    private readonly ICurrentOperator _actor;
    private readonly TimeProvider _clock;
    private readonly IDatabase _database;
}
