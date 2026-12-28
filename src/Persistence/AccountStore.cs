using System.Collections.Immutable;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Stores account credentials, quotas and operator registrations.
/// </summary>
public sealed class AccountStore : IAccountStore
{
    /// <summary>
    /// Sets up agent and operator account storage.
    /// </summary>
    /// <param name="writer">
    /// Commits changes and records the responsible operator in the journal.
    /// </param>
    /// <param name="database">
    /// Opens the account and credential tables for lookup.
    /// </param>
    /// <param name="clock">
    /// Determines which credentials and handover windows are active.
    /// </param>
    /// <param name="actor">
    /// Identifies the signed-in operator to prevent self-revocation.
    /// </param>
    public AccountStore(
        IRegistryWriter writer,
        IDatabase database,
        TimeProvider clock,
        ICurrentOperator actor)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(actor);
        _writer = writer;
        _database = database;
        _clock = clock;
        _actor = actor;
    }

    /// <inheritdoc/>
    public AgentId? Find(string digest)
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var now = _clock.GetUtcNow().ToUnixTimeMilliseconds();
        var match = tx.Query("""
            UPDATE agents SET last_used=CASE WHEN digest=$p0 THEN $p1 ELSE last_used END,
                previous_used=CASE
                WHEN previous_digest=$p0 THEN $p1 ELSE previous_used END
            WHERE suspended=0 AND (digest=$p0 OR (previous_digest=$p0 AND retire_at>$p1))
            RETURNING id
            """, r => new AgentId(r.GetString(0)), digest, now).SingleOrDefault();
        tx.Commit();
        return match;
    }

    /// <inheritdoc/>
    public void Register(AgentId agent, string digest)
    {
        ArgumentNullException.ThrowIfNull(agent);
        _writer.Write("Register agent", agent.Value, tx =>
            tx.Execute("""
                INSERT INTO agents(id,digest,credential)
                VALUES ($p0,$p1,lower(hex(randomblob(16))))
                """, agent.Value, digest));
    }

    /// <inheritdoc/>
    public void Remove(AgentId agent, long? revision = null)
    {
        ArgumentNullException.ThrowIfNull(agent);
        _writer.Write("Remove agent", agent.Value,
            tx =>
            {
                tx.RequireRevision(revision);
                if (tx.Execute("DELETE FROM agents WHERE id=$p0", agent.Value) != 1)
                    throw new ConflictException("The agent no longer exists.");
            });
    }

    /// <inheritdoc/>
    public void Suspend(AgentId agent, bool suspended, long? revision = null)
    {
        ArgumentNullException.ThrowIfNull(agent);
        _writer.SetRegistrationValue(suspended ? "Suspend agent" : "Resume agent",
            agent.Value, Convert.ToInt32(suspended),
            "SELECT suspended FROM agents WHERE id=$p0",
            "UPDATE agents SET suspended=$p0 WHERE id=$p1", revision);
    }

    /// <inheritdoc/>
    public void Rotate(AgentId agent, string digest, long? revision = null)
    {
        ArgumentNullException.ThrowIfNull(agent);
        _writer.Write("Rotate token", agent.Value, tx =>
        {
            tx.RequireRevision(revision);
            if (tx.Execute("""
                UPDATE agents
                SET digest=$p1,credential=lower(hex(randomblob(16))),last_used=NULL,
                    previous_id=NULL,previous_digest=NULL,previous_used=NULL,retire_at=NULL
                WHERE id=$p0
                """, agent.Value, digest) != 1)
            {
                throw new ConflictException("Unknown agent.");
            }
        });
    }

    /// <inheritdoc/>
    public void RegisterOperator(OperatorAccount account, string digest)
    {
        ArgumentNullException.ThrowIfNull(account);
        _writer.Write($"Create {account.Permission}", account.Id.Value, tx =>
            tx.Execute(
                "INSERT INTO operators VALUES ($p0,$p1,$p2,lower(hex(randomblob(16))))",
                account.Id.Value, digest, account.Permission));
    }

    /// <inheritdoc/>
    public void RevokeOperator(OperatorId id, RegistrationId? registration = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        _writer.Write("Revoke operator", id.Value, tx =>
    {
        if (_actor.Name == id.Value ||
            tx.Execute("DELETE FROM operators WHERE id=$p0 AND " +
                "($p1 IS NULL OR registration=$p1)", id.Value, registration?.Value) == 0)
        {
            throw new ConflictException("Refresh and choose another active operator.");
        }
    });
    }

    /// <inheritdoc/>
    public OperatorAccount? FindOperator(string digest)
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query(
            "SELECT id,permission,registration FROM operators WHERE digest=$p0",
            ReadOperator, digest).SingleOrDefault();
    }

    /// <inheritdoc/>
    public ImmutableArray<OperatorAccount> Operators()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT id,permission,registration FROM operators ORDER BY id",
            ReadOperator);
    }

    private static OperatorAccount ReadOperator(SqliteDataReader row) =>
        new(new(row.GetString(0)), row.GetString(1))
        { Registration = (string)row["registration"] };

    /// <inheritdoc/>
    public void Budget(AgentId agent, int limit, long? revision = null)
    {
        ArgumentNullException.ThrowIfNull(agent);
        _writer.SetRegistrationValue("Agent budget", agent.Value, limit,
            "SELECT budget FROM agents WHERE id=$p0",
            "UPDATE agents SET budget=$p0 WHERE id=$p1", revision);
    }

    /// <inheritdoc/>
    public void StartHandover(
        AgentId agent,
        HandoverWindow window,
        string digest,
        long? revision = null)
    {
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentException.ThrowIfNullOrWhiteSpace(digest);
        var id = Guid.NewGuid().ToString("N");
        _writer.Write("Start token handover",
            $"{agent.Value}/{id} until {window.Until:O}", tx =>
        {
            var now = _clock.GetUtcNow();
            tx.RequireRevision(revision);
            window.Validate(now);
            if (tx.Execute("""
                UPDATE agents SET previous_id=credential,
                previous_digest=digest,previous_used=last_used,
                    retire_at=$p1,credential=$p2,digest=$p3,last_used=NULL
                WHERE id=$p0 AND (retire_at IS NULL OR retire_at<=$p4)
                """, agent.Value, window.Until.ToUnixTimeMilliseconds(),
                    id, digest, now.ToUnixTimeMilliseconds()) != 1)
            {
                throw new ConflictException("Unknown agent or handover already active.");
            }
        });
    }

    /// <inheritdoc/>
    public CredentialActivity Credentials(AgentId agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        var now = _clock.GetUtcNow().ToUnixTimeMilliseconds();
        return tx.Query("""
            SELECT credential, last_used, previous_id, previous_used, retire_at
            FROM agents WHERE id=$p0
            """, r => r["retire_at"] is long until && until > now
                ? new CredentialActivity(ReadCredential(r, "credential"), r["last_used"] as long?,
                    ReadCredential(r, "previous_id"), r["previous_used"] as long?, until)
                : new CredentialActivity(ReadCredential(r, "credential"),
                    r["last_used"] as long?, null, null, null),
            agent.Value).SingleOrDefault() ??
                throw new ConflictException("Unknown agent.");
    }

    /// <inheritdoc/>
    public void CloseHandover(AgentId agent, CredentialId current, bool cancel)
    {
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(current);
        _writer.Write(cancel ? "Cancel token handover" : "Finish token handover",
            $"{agent.Value}/{current.Value:N}", tx =>
        {
            if (tx.Execute("""
                UPDATE agents SET credential=CASE
                WHEN $p3 THEN previous_id ELSE credential END,
                    digest=CASE WHEN $p3 THEN previous_digest ELSE digest END,
                    last_used=CASE WHEN $p3 THEN previous_used ELSE last_used END,
                    previous_id=NULL,previous_digest=NULL,
                    previous_used=NULL,retire_at=NULL
                WHERE id=$p0 AND credential=$p1 AND retire_at>$p2
                """, agent.Value, current.Value.ToString("N"),
                    _clock.GetUtcNow().ToUnixTimeMilliseconds(), cancel) != 1)
            {
                throw new ConflictException("This handover is no longer active.");
            }
        });
    }

    private static CredentialId ReadCredential(SqliteDataReader row, string column) =>
        new(Guid.ParseExact((string)row[column], "N"));

    private readonly IRegistryWriter _writer;
    private readonly IDatabase _database;
    private readonly TimeProvider _clock;
    private readonly ICurrentOperator _actor;
}
