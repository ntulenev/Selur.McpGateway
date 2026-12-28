using System.Collections.Immutable;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Runs a catalog, account or policy mutation under the shared SQLite writer lock.
/// </summary>
public sealed class RegistryWriter : IRegistryWriter
{
    /// <summary>
    /// Uses the host clock and operator for every audited write.
    /// </summary>
    /// <param name="database">
    /// The shared database and writer lock.
    /// </param>
    /// <param name="actor">
    /// The operator making the change.
    /// </param>
    /// <param name="clock">
    /// The host policy clock.
    /// </param>
    public RegistryWriter(
        IDatabase database,
        ICurrentOperator actor,
        TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(clock);
        _database = database;
        _actor = actor;
        _clock = clock;
    }

    /// <inheritdoc/>
    public long Write(
        string action,
        string target,
        Action<SqliteTransaction> change,
        ReviewEvidence? review = null,
        ImmutableArray<PolicyEdit> edits = default,
        ProposalReference? proposal = null,
        DirectPolicyWrite? direct = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        return Commit(new SqliteSession(tx), action, target, _ =>
        {
            change(tx);
            return true;
        }, review, edits, proposal, direct);
    }

    long IRegistryWriter.Mutate(
        string action,
        string target,
        Action<IStorageTransaction> change,
        ReviewEvidence? review,
        ImmutableArray<PolicyEdit> edits,
        ProposalReference? proposal,
        DirectPolicyWrite? direct)
    {
        ArgumentNullException.ThrowIfNull(change);
        using var writer = _database.Writer.EnterScope();
        using var tx = _database.Begin();
        return Commit(tx, action, target, session =>
        {
            change(session);
            return true;
        }, review, edits, proposal, direct);
    }

    private long Commit(
        IStorageTransaction tx,
        string action,
        string target,
        Func<IStorageTransaction, bool> apply,
        ReviewEvidence? review = null,
        ImmutableArray<PolicyEdit> edits = default,
        ProposalReference? proposal = null,
        DirectPolicyWrite? direct = null)
    {
        try
        {
            var before = edits.IsDefaultOrEmpty ? null :
                SnapshotReader.Workspace(tx, _clock.GetUtcNow());
            if (direct != null && !direct.RequiresWrite(before!, edits.Single()))
                return before!.Directory.Revision;
            if (!apply(tx))
                return tx.Revision();
            if (!edits.IsDefaultOrEmpty)
            {
                var now = _clock.GetUtcNow();
                foreach (var edit in edits)
                    edit.ValidateDeadline(now);
            }
            tx.Execute("INSERT INTO changes(at,actor,action,target,review_evidence) " +
                "VALUES ($p0,$p1,$p2,$p3,$p4)",
                _clock.GetUtcNow().ToString("O"), _actor.Name, action, target,
                review == null ? null : PolicyJson.Serialize(review));
            var revision = tx.Revision();
            if (proposal?.Author != null)
                tx.Execute("""
                    INSERT INTO proposal_activity(proposal,version,
                    author,actor,action,at,revision)
                    VALUES ($p0,$p1,$p2,$p3,'Published',$p4,$p5)
                    """, proposal.Id.Value.ToString("N"),
                    proposal.Version, proposal.Author, _actor.Name,
                    _clock.GetUtcNow().ToUnixTimeMilliseconds(), revision);
            if (before != null)
            {
                foreach (var edit in edits)
                    tx.Execute("INSERT OR REPLACE INTO target_revisions VALUES ($p0,$p1)",
                        edit.Key, revision);
                PolicyJournal.Record(tx, revision, before,
                    SnapshotReader.Workspace(tx, _clock.GetUtcNow()), edits);
            }
            tx.Commit();
            return revision;
        }
        catch (SqliteException error) when (error.SqliteErrorCode == CONSTRAINT)
        {
            throw new ConflictException("Duplicate registration or missing dependency.");
        }
    }

    /// <inheritdoc/>
    public void SetRegistrationValue(
        string action,
        string id,
        int value,
        string query,
        string sql,
        long? revision = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        using var writer = _database.Writer.EnterScope();
        using var transaction = _database.Begin();
        Commit(transaction, action, id, tx =>
        {
            tx.RequireRevision(revision);
            var current = tx.Query(query, row => (int?)row.GetInt32(0), id)
                .SingleOrDefault() ?? throw new ConflictException("Unknown target.");
            if (current == value)
                return false;
            if (tx.Execute(sql, value, id) != 1)
                throw new ConflictException("Unknown target.");
            return true;
        });
    }

    private const int CONSTRAINT = 19;
    private readonly IDatabase _database;
    private readonly ICurrentOperator _actor;
    private readonly TimeProvider _clock;
}
