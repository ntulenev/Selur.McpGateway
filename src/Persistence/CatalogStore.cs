using System.Collections.Immutable;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Stores discovered tools, service limits and comparison schedules.
/// </summary>
public sealed class CatalogStore : ICatalogStore, ISecretStore
{
    /// <summary>
    /// Sets up catalog storage and scheduled service comparisons.
    /// </summary>
    /// <param name="writer">
    /// Commits changes and records the responsible operator in the journal.
    /// </param>
    /// <param name="database">
    /// Provides access to service registrations and comparison schedules.
    /// </param>
    /// <param name="clock">
    /// Timestamps catalog changes and determines when checks are due.
    /// </param>
    /// <param name="actor">
    /// Identifies the operator scheduling the catalog checks.
    /// </param>
    /// <param name="protection">
    /// Creates the protector used to store upstream credentials.
    /// </param>
    public CatalogStore(
        IRegistryWriter writer,
        IDatabase database,
        TimeProvider clock,
        ICurrentOperator actor,
        IDataProtectionProvider protection)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(protection);
        _writer = writer;
        _database = database;
        _clock = clock;
        _actor = actor;
        _protection = protection.CreateProtector("Selur.ServiceKey.v1");
    }

    /// <inheritdoc/>
    public ServiceKey Get(Service service)
    {
        ArgumentNullException.ThrowIfNull(service);
        var source = service.Id;
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        var encrypted = tx.Query("""
            SELECT protected_key FROM secrets JOIN services ON services.id=secrets.source
            WHERE source=$p0 AND endpoint=$p1 AND services.binding_id IS $p2
            """, r => r.GetString(0), source.Value,
                service.Endpoint.Address.AbsoluteUri, service.BindingId).SingleOrDefault()
            ?? throw new ServiceException();
        return new(_protection.CreateProtector(source.Value).Unprotect(encrypted));
    }

    /// <inheritdoc/>
    public void Save(
        Service service,
        ServiceKey key,
        ImmutableArray<ToolDefinition> tools,
        bool replace,
        ImmutableArray<PolicySuite> compared = default)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(key);
        var source = service.Id.Value;
        var encrypted = _protection.CreateProtector(source).Protect(key.Value);
        _writer.Write(replace ? "Refresh service" : "Connect service", source, tx =>
        {
            VerifyComparison(tx, replace ? service.Revision : null, compared);
            if (!replace)
            {
                tx.Execute("INSERT INTO services(id,endpoint) VALUES ($p0,$p1)",
                    source, service.Endpoint.Address.AbsoluteUri);
            }

            if (tx.Execute(
                "UPDATE services SET discovered=$p0 WHERE id=$p1 AND endpoint=$p2",
                _clock.GetUtcNow().ToUnixTimeMilliseconds(),
                source, service.Endpoint.Address.AbsoluteUri) != 1)
            {
                throw new ConflictException("The registration changed during discovery.");
            }
            tx.Execute("INSERT OR REPLACE INTO secrets VALUES ($p0,$p1)",
                source, encrypted);
            var binding = service.Binding == null ? null :
                JsonSerializer.Serialize(service.Binding);
            if (binding != null && binding.Contains(key.Value, StringComparison.Ordinal))
            {
                throw new ConflictException(
                    "Keep credentials out of operation definitions.");
            }
            var priorBinding = tx.Query("SELECT binding FROM services WHERE id=$p0",
                row => row["binding"] as string, source).Single();
            if (priorBinding == null ? binding != null :
                service.Binding == null ||
                !JsonSerializer.Deserialize<RestBinding>(priorBinding)!
                    .Matches(service.Binding))
            {
                if (replace && (priorBinding == null || binding == null))
                {
                    throw new ConflictException("Cannot change a service transport.");
                }
                tx.Execute("DELETE FROM tools WHERE source=$p0", source);
                tx.Execute("UPDATE services " +
                    "SET binding=$p0,binding_id=lower(hex(randomblob(16))) WHERE id=$p1",
                    binding, source);
            }
            tx.Execute("""
                UPDATE catalog_checks
                SET ticket=NULL,attempted=NULL,succeeded=NULL,failed=0,
                    differences=NULL,observed=NULL,due=0 WHERE source=$p0
                """, source);
            var prior = tx.Query("SELECT name, schema FROM tools WHERE source=$p0",
                r => (Name: r.GetString(0), Schema: r.GetString(1)), source);
            foreach (var old in prior)
            {
                if (!tools.Any(t => t.Id.Name.Value == old.Name &&
                    SchemaComparison.Equivalent(old.Schema, t.Schema)))
                {
                    // Foreign key cascade revokes old grants on removal or schema drift.
                    tx.Execute("DELETE FROM tools WHERE source=$p0 AND name=$p1",
                        source, old.Name);
                }
            }

            foreach (var tool in tools)
            {
                tx.Execute("""
                    INSERT INTO tools(source,name,description,schema,parameters,required)
                    VALUES ($p0,$p1,$p2,$p3,$p4,$p5)
                    ON CONFLICT(source,name) DO UPDATE
                    SET description=excluded.description
                    """, source, tool.Id.Name.Value, tool.Description, tool.Schema,
                    PolicyJson.Encode(tool.Parameters), PolicyJson.Encode(tool.Required));
                if (tool.MandatoryReview)
                {
                    tx.Execute("UPDATE tools SET review=1 WHERE source=$p0 AND name=$p1",
                        source, tool.Id.Name.Value);
                }
            }
        });
    }

    /// <inheritdoc/>
    public void Capacity(SourceId source, int limit, long? revision = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        _writer.SetRegistrationValue("Service capacity", source.Value, limit,
            "SELECT capacity FROM services WHERE id=$p0",
            "UPDATE services SET capacity=$p0 WHERE id=$p1", revision);
    }

    /// <inheritdoc/>
    public void Disable(SourceId source, bool disabled, long? revision = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        _writer.SetRegistrationValue(disabled ? "Suspend service" : "Resume service",
            source.Value, Convert.ToInt32(disabled),
            "SELECT disabled FROM services WHERE id=$p0",
            "UPDATE services SET disabled=$p0 WHERE id=$p1", revision);
    }

    /// <inheritdoc/>
    public void Disconnect(SourceId source, long? revision = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        _writer.Write("Remove service", source.Value, tx =>
        {
            tx.RequireRevision(revision);
            tx.Execute("DELETE FROM tools WHERE source=$p0", source.Value);
            tx.Execute("DELETE FROM secrets WHERE source=$p0", source.Value);
            if (tx.Execute("DELETE FROM services WHERE id=$p0", source.Value) != 1)
                throw new ConflictException("The service no longer exists.");
        });
    }

    /// <inheritdoc/>
    public CatalogStatus Monitor(SourceId source)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT * FROM catalog_checks WHERE source=$p0",
            r => new CatalogStatus(Convert.ToInt32(r["minutes"]), r["attempted"] as long?,
                r["succeeded"] as long?, (long)r["failed"] != 0,
                r["differences"] is string json ?
                    JsonSerializer.Deserialize<CatalogChange[]>(json)! : [],
                r["observed"] as long?), source.Value).SingleOrDefault() ??
                    new(0, null, null, false, [], null);
    }

    /// <inheritdoc/>
    public void Schedule(
        SourceId source,
        int minutes,
        long? revision = null,
        int? expectedMinutes = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        const int minimum = 5;
        const int maximum = 1440;
        if (minutes != 0 && minutes is < minimum or > maximum)
        {
            throw new ArgumentException("Choose zero or 5–1440 minutes.");
        }
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        tx.RequireRevision(revision);
        // Worker observations are independent of the operator's chosen interval.
        var current = tx.Query("""
            SELECT COALESCE(c.minutes, 0)
            FROM services s LEFT JOIN catalog_checks c ON c.source=s.id
            WHERE s.id=$p0 AND s.binding IS NULL
            """, row => (int?)row.GetInt32(0), source.Value).SingleOrDefault()
            ?? throw new ConflictException("Select a registered MCP service.");
        if (expectedMinutes.HasValue && expectedMinutes != current)
            throw new ConflictException(
                "The schedule changed. Reopen Monitor to review the current interval.");
        if (minutes == current)
            return;
        tx.Execute("""
            INSERT INTO catalog_checks(source,minutes,due,actor)
                VALUES ($p0,$p1,0,$p2)
            ON CONFLICT(source) DO UPDATE SET minutes=$p1,due=0,actor=$p2,ticket=NULL
            """, source.Value, minutes, _actor.Name);
        tx.Commit();
    }

    /// <inheritdoc/>
    public CatalogJob? ReserveComparison()
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var now = _clock.GetUtcNow();
        var item = tx.Query("""
            SELECT source,minutes FROM catalog_checks JOIN services ON id=source
            WHERE minutes>0 AND disabled=0 AND binding IS NULL
            AND due<=$p0 ORDER BY due,source LIMIT 1
            """, r => (Source: r.GetString(0), Minutes: r.GetInt32(1)),
                now.ToUnixTimeMilliseconds());
        if (item.IsEmpty)
        {
            return null;
        }
        var (source, minutes) = item[0];
        var job = new CatalogJob(new(source),
            tx.Revision(), Guid.NewGuid().ToString("N"));
        tx.Execute(
            "UPDATE catalog_checks SET attempted=$p0,due=$p1,ticket=$p2 WHERE source=$p3",
            now.ToUnixTimeMilliseconds(),
            now.AddMinutes(minutes).ToUnixTimeMilliseconds(), job.Ticket, source);
        tx.Commit();
        return job;
    }

    /// <inheritdoc/>
    public void FinishComparison(CatalogJob job, CatalogChange[]? changes)
    {
        ArgumentNullException.ThrowIfNull(job);
        var json = changes == null ? null : JsonSerializer.Serialize(changes);
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        if (tx.Revision() != job.Revision || json == null)
        {
            tx.Execute("UPDATE catalog_checks SET failed=1,ticket=NULL " +
                "WHERE source=$p0 AND ticket=$p1",
                job.Source.Value, job.Ticket);
        }
        else
        {
            tx.Execute("""
                UPDATE catalog_checks SET failed=0,succeeded=$p2,
                differences=$p3,observed=$p4,ticket=NULL
                WHERE source=$p0 AND ticket=$p1
                """, job.Source.Value, job.Ticket,
                    _clock.GetUtcNow().ToUnixTimeMilliseconds(), json, job.Revision);
        }
        tx.Commit();
    }

    /// <inheritdoc/>
    public void ConfirmUnchanged(
        Service service,
        ImmutableArray<PolicySuite> compared = default)
    {
        ArgumentNullException.ThrowIfNull(service);
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var revision = service.Revision ??
            throw new ConflictException("Repeat discovery with a current revision.");
        VerifyComparison(tx, revision, compared);
        if (!tx.Query("""
            SELECT 1 FROM services WHERE id=$p0 AND endpoint=$p1 AND binding_id IS $p2
            """, _ => true, service.Id.Value,
            service.Endpoint.Address.AbsoluteUri, service.BindingId).SingleOrDefault())
        {
            throw new ConflictException("The registration changed during discovery.");
        }
        if (service.Binding == null)
        {
            tx.Execute("UPDATE services SET discovered=$p0 WHERE id=$p1",
                _clock.GetUtcNow().ToUnixTimeMilliseconds(), service.Id.Value);
        }
        tx.Commit();
    }

    private static void VerifyComparison(
        SqliteTransaction tx,
        long? revision,
        ImmutableArray<PolicySuite> compared)
    {
        if (!compared.IsDefault &&
            !tx.Query("SELECT name,version FROM current_suites ORDER BY name",
            r => (r.GetString(0), r.GetInt64(1)))
                .SequenceEqual(compared.Select(s => (s.Name, s.Version))))
        {
            throw new ConflictException("Policy tests changed. Repeat discovery.");
        }
        if (revision.HasValue && revision != tx.Revision())
        {
            throw new ConflictException("The writer changed. Repeat discovery.");
        }
    }

    private readonly IRegistryWriter _writer;
    private readonly IDatabase _database;
    private readonly TimeProvider _clock;
    private readonly ICurrentOperator _actor;
    private readonly IDataProtector _protection;
}
