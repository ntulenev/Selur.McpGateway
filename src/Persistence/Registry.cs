using System.Collections.Immutable;
using System.Text.Json;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Coordinates policy snapshots, publication and journaled writes.
/// </summary>
public sealed class Registry : IPolicyStore, IBaselineStore
{
    /// <summary>
    /// Sets up policy publication, history and baseline management.
    /// </summary>
    /// <param name="writer">
    /// Commits changes and records the responsible operator in the journal.
    /// </param>
    /// <param name="database">
    /// Opens the gateway database for consistent policy reads.
    /// </param>
    /// <param name="actor">
    /// Identifies the operator recording baselines and drift exceptions.
    /// </param>
    /// <param name="clock">
    /// Evaluates permission lifetimes and timestamps policy observations.
    /// </param>
    public Registry(
        IRegistryWriter writer,
        IDatabase database,
        ICurrentOperator actor,
        TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(clock);
        _writer = writer;
        _database = database;
        _actor = actor;
        _clock = clock;
    }

    /// <inheritdoc/>
    public DirectorySnapshot Read()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return SnapshotReader.Read(tx, _clock.GetUtcNow());
    }

    /// <inheritdoc/>
    public void Assign(
        Assignment assignment,
        bool enabled,
        PolicyCondition? condition = null)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        _writer.Write(enabled ? "Assign" : "Revoke",
            $"{assignment.Agent.Value}/{assignment.Project.Value}" +
            $"/{assignment.Role.Value}",
            tx => SaveAssignment(tx, assignment, enabled),
            edits: [new(assignment, null, null, [], null, enabled)],
            direct: new(condition));
    }

    private static void SaveAssignment(
        SqliteTransaction tx,
        Assignment assignment,
        bool enabled) =>
        tx.Execute(enabled
            ? "INSERT OR REPLACE INTO assignments " +
                "VALUES ($p0,$p1,$p2,$p3,lower(hex(randomblob(16))))"
            : "DELETE FROM assignments WHERE agent=$p0 AND role=$p1 AND project=$p2",
            assignment.Agent.Value, assignment.Role.Value, assignment.Project.Value,
            assignment.Expires?.ToUnixTimeMilliseconds());

    private static void SaveGrant(SqliteTransaction tx, Grant grant)
    {
        var rules = grant.Rules.Select(r => new StoredRule(r.Name.Value, [.. r.Values]));
        var written = tx.Execute("""
                INSERT OR REPLACE INTO grants SELECT $p0, source, name, $p3,
                $p5, lower(hex(randomblob(16))), $p6 FROM tools
                WHERE source=$p1 AND name=$p2 AND schema=$p4
                """, grant.Role.Value,
                grant.Tool.Id.Source.Value, grant.Tool.Id.Name.Value,
                JsonSerializer.Serialize(rules), grant.Tool.Schema,
                grant.Expires?.ToUnixTimeMilliseconds(), grant.Origin);
        if (written == 0)
        {
            throw new ConflictException("The tool changed. Review it again.");
        }
    }

    /// <inheritdoc/>
    public void Permit(
        Grant grant,
        PolicyCondition? condition = null)
    {
        ArgumentNullException.ThrowIfNull(grant);
        _writer.Write("Grant", $"{grant.Role.Value}/{grant.Tool.Id.Qualified}",
            tx => SaveGrant(tx, grant),
            edits: [new(null, grant.Tool.Id, grant.Role,
                grant.Rules, grant.Expires, true) { Origin = grant.Origin }],
            direct: new(condition, Schema: grant.Tool.Schema));
    }

    /// <inheritdoc/>
    public void Deny(
        RoleId role,
        ToolId tool,
        PolicyCondition? condition = null)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(tool);
        _writer.Write("Withdraw", $"{role.Value}/{tool.Qualified}", tx => tx.Execute(
            "DELETE FROM grants WHERE role=$p0 AND source=$p1 AND tool=$p2",
            role.Value, tool.Source.Value, tool.Name.Value),
                edits: [new(null, tool, role, [], null, false)],
            direct: new(condition));
    }

    /// <inheritdoc/>
    public void Review(
        ToolId tool,
        bool required,
        ImmutableArray<ParameterName> projection = default,
        PolicyCondition? condition = null)
    {
        ArgumentNullException.ThrowIfNull(tool);
        var action = projection.IsDefault
            ? required ? "Require approval" : "Disable approval"
            : "Update approval and output settings";
        _writer.Write(action,
            tool.Qualified, tx =>
        {
            var mapping = tx.Query("SELECT binding FROM services WHERE id=$p0",
                row => row["binding"] as string, tool.Source.Value).SingleOrDefault();
            if (!required && mapping != null &&
                JsonSerializer.Deserialize<RestBinding>(mapping)!.Writes)
            {
                throw new ConflictException("This operation always requires review.");
            }
            if (tx.Execute("UPDATE tools SET review=$p0,projection=COALESCE($p3," +
                "projection) WHERE source=$p1 AND name=$p2",
                required, tool.Source.Value, tool.Name.Value,
                projection.IsDefault ? null : PolicyJson.Encode(projection)) == 0)
            {
                throw new ConflictException("Unknown tool.");
            }
        }, edits: [new(null, tool, null, [], null, required)],
            direct: new(condition, projection));
    }

    /// <inheritdoc/>
    public long Publish(PolicyDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var target = string.Join(", ", draft.Edits.Select(edit => edit.Target));
        var checks = draft.Preview.Checks;
        if (checks.Any(check => check.Required && !check.Passed))
        {
            throw new ConflictException(
                "Required policy tests failed. Correct and compare the draft again.");
        }
        foreach (var check in checks)
        {
            target += $" | {check.Name} v{check.Version}" +
                $" {(check.Passed ? "pass" : "fail")}";
        }
        if (draft.Preview.Proposal is { } saved)
            target += $" | proposal {saved.Id.Value:N} v{saved.Version}";
        if (draft.Preview.Proposal?.Author is string author)
            target += $" | submitted by {author}";
        return _writer.Write("Publish policy", target, tx =>
        {
            var now = _clock.GetUtcNow();
            var suites = tx.Query("SELECT name,version FROM current_suites ORDER BY name",
                r => (r.GetString(0), r.GetInt64(1)));
            if (!suites.SequenceEqual(checks.Select(c => (c.Name, c.Version))))
            {
                throw new ConflictException(
                    "Policy tests changed. Compare the draft again.");
            }
            var active = tx.Query("""
                SELECT id FROM approvals WHERE revision=$p0 AND expires>$p1
                AND status IN ('Approved','Waiting')
                ORDER BY rowid DESC
                """, r => new ApprovalId(Guid.ParseExact(r.GetString(0), "N")),
                    draft.Before.Revision, now.ToUnixTimeMilliseconds());
            if (draft.Before.Revision != tx.Revision() || draft.Preview.Until <= now ||
                !active.SequenceEqual(draft.Preview.Approvals))
            {
                throw new ConflictException(
                    "Permissions or pending approvals changed. Review again.");
            }
            VerifyCorrections(tx, draft.Edits);
            if (draft.Preview.Proposal is { } reference)
                ProposalStore.Consume(tx, _actor, reference, draft.Preview, now);
            foreach (var edit in draft.Edits)
            {
                if (edit.Assignment is { } member)
                {
                    SaveAssignment(tx, member, edit.Enabled);
                }
                else if (edit.Role == null)
                {
                    tx.Execute(
                        "UPDATE tools SET review=$p0 WHERE source=$p1 AND name=$p2",
                        edit.Enabled, edit.Tool!.Source.Value, edit.Tool.Name.Value);
                }
                else if (!edit.Enabled)
                {
                    tx.Execute(
                        "DELETE FROM grants WHERE role=$p0 AND source=$p1 AND tool=$p2",
                        edit.Role.Value, edit.Tool!.Source.Value, edit.Tool.Name.Value);
                }
                else
                {
                    SaveGrant(tx, draft.After.Grants.Single(g =>
                        g.Role == edit.Role && g.Tool.Id == edit.Tool));
                }
            }
        }, draft.Preview.Review, draft.Edits, draft.Preview.Proposal);
    }

    /// <inheritdoc/>
    public ImmutableArray<PolicySuite> Suites()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT * FROM current_suites ORDER BY name",
            r => new PolicySuite((string)r["name"],
                (long)r["version"], (long)r["required"] != 0,
                JsonSerializer.Deserialize<ImmutableArray<PolicyCase>>(
                    (string)r["examples"])));
    }

    /// <inheritdoc/>
    public PolicySuite SaveSuite(PolicySuite suite)
    {
        ArgumentNullException.ThrowIfNull(suite);
        suite.Validate();
        const int maxSuites = 20;
        var examples = JsonSerializer.Serialize(suite.Cases);
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var current = tx.Query("SELECT version FROM current_suites WHERE name=$p0",
            r => r.GetInt64(0), suite.Name).SingleOrDefault();
        if (current != suite.Version)
        {
            throw new ConflictException("Reload the current test suite before saving.");
        }
        if (current == 0 && tx.Query("SELECT count(*) FROM current_suites",
            r => r.GetInt32(0)).Single() >= maxSuites)
        {
            throw new ConflictException("Update one of the existing 20 suites.");
        }
        var saved = suite with { Version = current + 1 };
        tx.Execute("INSERT INTO policy_suites VALUES ($p0,$p1,$p2,$p3,$p4,$p5)",
            saved.Name, saved.Version, saved.Required, examples,
            _actor.Name, _clock.GetUtcNow().ToUnixTimeMilliseconds());
        tx.Commit();
        return saved;
    }

    /// <inheritdoc/>
    public PolicyWorkspace Workspace()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return Workspace(tx);
    }

    private PolicyWorkspace Workspace(SqliteTransaction tx) =>
        SnapshotReader.Workspace(tx, _clock.GetUtcNow());

    /// <inheritdoc/>
    public ImmutableArray<PolicyRevision> History(HistoryQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return PolicyJournal.Search(tx, query);
    }

    /// <inheritdoc/>
    public ImmutableArray<BaselineVersion> Baselines()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT name,version,role,author,revision " +
            "FROM role_baselines ORDER BY name,version DESC",
            r => new BaselineVersion((string)r["name"], (long)r["version"],
                (string)r["role"], (string)r["author"], (long)r["revision"]));
    }

    /// <inheritdoc/>
    public RoleBaseline Pin(string name, RoleId role, long revision, long replace)
    {
        ArgumentNullException.ThrowIfNull(role);
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var current = LatestBaseline(tx, name);
        if (revision != tx.Revision() || current != replace ||
            (replace != 0 && ReadBaseline(tx, name, replace).Role != role))
            throw new ConflictException(
                "Refresh the role and confirm the current baseline before replacing it.");
        var baseline = RoleBaseline.Pin(Workspace(tx),
            name, current + 1, role, _actor.Name);
        tx.Execute("INSERT INTO role_baselines VALUES ($p0,$p1,$p2,$p3,$p4,$p5)",
            name, baseline.Version, role.Value, _actor.Name,
            revision, PolicyJson.Serialize(baseline));
        tx.Commit();
        return baseline;
    }

    private static long LatestBaseline(SqliteTransaction tx, string name) =>
        tx.Query("SELECT COALESCE(MAX(version),0) FROM role_baselines WHERE name=$p0",
            r => r.GetInt64(0), name).Single();

    private static RoleBaseline ReadBaseline(
        SqliteTransaction tx,
        string name,
        long version) =>
        tx.Query("SELECT detail FROM role_baselines WHERE name=$p0 AND version=$p1",
            r => PolicyJson.Deserialize<RoleBaseline>(r.GetString(0)),
            name, version).SingleOrDefault()
            ?? throw new ConflictException("Refresh the list of pinned roles.");

    /// <inheritdoc/>
    public RoleComparison CompareRole(string name, long version)
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return CompareRole(tx, name, version);
    }

    private RoleComparison CompareRole(SqliteTransaction tx, string name, long version)
    {
        var baseline = ReadBaseline(tx, name, version);
        var live = Workspace(tx);
        var changes = baseline.Compare(live);
        var authors = tx.Query("""
            SELECT DISTINCT c.id,c.actor FROM target_revisions t
            JOIN changes c ON c.id=t.revision
            WHERE t.target LIKE 'control/%' OR substr(t.target,1,length($p0))=$p0
            """, r => (Revision: r.GetInt64(0), Actor: r.GetString(1)),
                $"grant/{baseline.Role.Value}/")
            .ToDictionary(x => x.Revision, x => x.Actor);
        var exceptions = tx.Query("SELECT target,detail FROM baseline_exceptions " +
            "WHERE name=$p0 AND version=$p1",
            r => (Key: r.GetString(0), Value: PolicyJson
                .Deserialize<DriftException>(r.GetString(1))), name, version)
            .ToDictionary(x => x.Key, x => x.Value);
        return new(baseline, live.Directory.Revision, version == LatestBaseline(tx, name),
            [.. changes.Select(d => d with
            {
                Actor = authors.GetValueOrDefault(d.Revision),
                Exception = exceptions.TryGetValue(d.Observed.Edit.Key, out var item) &&
                    item.Until > live.Directory.AsOf &&
                        item.Observed.Matches(d.Observed) ? item : null
            })]);
    }

    /// <inheritdoc/>
    public void Except(
        string name,
        long version,
        long revision,
        string key,
        string reason,
        DateTimeOffset until)
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var report = CompareRole(tx, name, version);
        var diff = report.Differences.SingleOrDefault(d => d.Observed.Edit.Key == key);
        if (!report.Current || report.Revision != revision ||
            diff == null || diff.Exception != null)
            throw new ConflictException("Compare the current role again.");
        var item = DriftException.Create(_actor.Name, reason,
            until, _clock.GetUtcNow(), diff.Observed);
        tx.Execute("INSERT OR REPLACE INTO baseline_exceptions VALUES ($p0,$p1,$p2,$p3)",
            name, version, key, PolicyJson.Serialize(item));
        tx.Commit();
    }

    private void VerifyCorrections(SqliteTransaction tx, ImmutableArray<PolicyEdit> edits)
    {
        var corrections = edits.Where(e => e.Correction != null)
            .GroupBy(e => (e.Correction!.Name, e.Correction.Version));
        foreach (var group in corrections)
        {
            var report = CompareRole(tx, group.Key.Name, group.Key.Version);
            if (!report.Current || group.Any(edit => !report.Differences.Any(d =>
                d.CanCorrect && edit.Correction!.Observed.Matches(d.Observed))))
                throw new ConflictException(
                    "The baseline, exception or permission changed. Compare again.");
        }
    }

    private readonly IRegistryWriter _writer;
    private readonly IDatabase _database;
    private readonly ICurrentOperator _actor;
    private readonly TimeProvider _clock;
}
