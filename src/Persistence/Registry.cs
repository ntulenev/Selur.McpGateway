using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Persists account, policy and discovery updates in atomic transactions.
/// </summary>
public sealed class Registry : IRegistry, ISecretStore
{
    /// <summary>
    /// Creates the registry and its source-specific credential protector.
    /// </summary>
    /// <param name="database">
    /// The shared connection factory.
    /// </param>
    /// <param name="protection">
    /// The host key ring.
    /// </param>
    /// <param name="actor">
    /// The current operator.
    /// </param>
    /// <param name="clock">
    /// The time source for policy changes.
    /// </param>
    public Registry(IDatabase database, IDataProtectionProvider protection, ICurrentOperator actor, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(protection);
        _actor = actor ?? throw new ArgumentNullException(nameof(actor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _database = database;
        _protection = protection.CreateProtector("Selur.ServiceKey.v1");
    }

    /// <inheritdoc/>
    public DirectorySnapshot Read()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return Read(tx);
    }

    private DirectorySnapshot Read(SqliteTransaction tx)
    {
        var agents = tx.Query("SELECT id FROM agents ORDER BY id", r => new AgentId(r.GetString(0)));
        var revision = tx.Revision();
        var services = tx.Query("SELECT id,endpoint,disabled,discovered,binding,binding_id FROM services ORDER BY id",
            r => new Service(new(r.GetString(0)), new(new Uri(r.GetString(1))))
            {
                BindingId = r["binding_id"] as string,
                Binding = r["binding"] is string json ? JsonSerializer.Deserialize<RestBinding>(json) : null,
                Revision = revision,
                Disabled = (long)r["disabled"] != 0,
                Discovered = r["discovered"] is long value ? DateTimeOffset.FromUnixTimeMilliseconds(value) : null
            });
        var bindings = services.Where(s => s.Binding?.Writes == true).Select(s => s.Id).ToHashSet();
        var tools = tx.Query("SELECT * FROM tools ORDER BY source, name", row =>
        {
            var tool = ReadTool(row);
            return bindings.Contains(tool.Id.Source) ? tool with { MandatoryReview = true, Review = true } : tool;
        });
        var assignments = tx.Query("SELECT * FROM assignments ORDER BY agent, role, project",
            r => new Assignment(new((string)r["agent"]), new((string)r["role"]), new((string)r["project"]))
            { Expires = Expiry(r), Version = r["version"] as string });
        var definitions = tools.ToDictionary(t => t.Id);
        var grants = tx.Query("SELECT * FROM grants ORDER BY role, source, tool", r =>
        {
            var id = new ToolId(new((string)r["source"]), new((string)r["tool"]));
            var rules = JsonSerializer.Deserialize<StoredRule[]>((string)r["rules"])!;
            return new Grant(new((string)r["role"]), definitions[id],
                rules.Select(p => new ParameterRule(new(p.Name), [.. p.Values])))
            { Expires = Expiry(r), Version = r["version"] as string, Origin = r["origin"] as string };
        });
        var suspended = tx.Query("SELECT id FROM agents WHERE suspended=1", r => new AgentId(r.GetString(0)));
        var budgets = tx.Query("""
            SELECT a.id,a.budget,(SELECT count(*) FROM calls c
            WHERE c.agent=a.id AND c.allowed=1 AND c.started>$p0) FROM agents a
            """, ReadUsage, _clock.GetUtcNow().AddMinutes(-1).ToString("O"));
        var capacity = tx.Query("""
            SELECT s.id,s.capacity,(SELECT count(*) FROM calls c
            WHERE c.source=s.id AND c.outcome='Pending') FROM services s
            """, ReadUsage);
        return new(agents, services, tools, assignments, grants) { Budgets = budgets, Capacity = capacity, Suspended = suspended, Revision = revision, AsOf = _clock.GetUtcNow() };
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
                previous_used=CASE WHEN previous_digest=$p0 THEN $p1 ELSE previous_used END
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
        Write("Register agent", agent.Value, tx => tx.Execute("INSERT INTO agents(id,digest,credential) VALUES ($p0,$p1,lower(hex(randomblob(16))))", agent.Value, digest));
    }

    /// <inheritdoc/>
    public void Remove(AgentId agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        Write("Remove agent", agent.Value, tx => tx.Execute("DELETE FROM agents WHERE id=$p0", agent.Value));
    }

    /// <inheritdoc/>
    public void Assign(Assignment assignment, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        Write(enabled ? "Assign" : "Revoke",
            $"{assignment.Agent.Value}/{assignment.Project.Value}/{assignment.Role.Value}", tx => SaveAssignment(tx, assignment, enabled),
            edits: [new(assignment, null, null, [], null, enabled)]);
    }

    private static void SaveAssignment(SqliteTransaction tx, Assignment assignment, bool enabled) =>
        tx.Execute(enabled
            ? "INSERT OR REPLACE INTO assignments VALUES ($p0,$p1,$p2,$p3,lower(hex(randomblob(16))))"
            : "DELETE FROM assignments WHERE agent=$p0 AND role=$p1 AND project=$p2",
            assignment.Agent.Value, assignment.Role.Value, assignment.Project.Value, assignment.Expires?.ToUnixTimeMilliseconds());

    private static void SaveGrant(SqliteTransaction tx, Grant grant)
    {
        var rules = grant.Rules.Select(r => new StoredRule(r.Name.Value, [.. r.Values]));
        var written = tx.Execute("""
                INSERT OR REPLACE INTO grants SELECT $p0, source, name, $p3, $p5, lower(hex(randomblob(16))), $p6 FROM tools
                WHERE source=$p1 AND name=$p2 AND schema=$p4
                """, grant.Role.Value, grant.Tool.Id.Source.Value, grant.Tool.Id.Name.Value,
                JsonSerializer.Serialize(rules), grant.Tool.Schema, grant.Expires?.ToUnixTimeMilliseconds(), grant.Origin);
        if (written == 0)
        {
            throw new ConflictException("The tool changed. Review it again.");
        }
    }

    /// <inheritdoc/>
    public void Permit(Grant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        Write("Grant", $"{grant.Role.Value}/{grant.Tool.Id.Qualified}", tx => SaveGrant(tx, grant),
            edits: [new(null, grant.Tool.Id, grant.Role, grant.Rules, grant.Expires, true)]);
    }

    /// <inheritdoc/>
    public void Deny(RoleId role, ToolId tool)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(tool);
        Write("Withdraw", $"{role.Value}/{tool.Qualified}", tx => tx.Execute("DELETE FROM grants WHERE role=$p0 AND source=$p1 AND tool=$p2",
            role.Value, tool.Source.Value, tool.Name.Value), edits: [new(null, tool, role, [], null, false)]);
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
            """, r => r.GetString(0), source.Value, service.Endpoint.Address.AbsoluteUri, service.BindingId).SingleOrDefault()
            ?? throw new ServiceException();
        return new(_protection.CreateProtector(source.Value).Unprotect(encrypted));
    }

    /// <inheritdoc/>
    public void Save(Service service, ServiceKey key, ImmutableArray<ToolDefinition> tools, bool replace,
        ImmutableArray<PolicySuite> compared = default)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(key);
        var source = service.Id.Value;
        var encrypted = _protection.CreateProtector(source).Protect(key.Value);
        Write(replace ? "Refresh service" : "Connect service", source, tx =>
        {
            if (!compared.IsDefault && !tx.Query("SELECT name,version FROM current_suites ORDER BY name",
                r => (r.GetString(0), r.GetInt64(1))).SequenceEqual(compared.Select(s => (s.Name, s.Version))))
            {
                throw new ConflictException("Policy tests changed. Repeat discovery.");
            }
            if (replace && service.Revision is { } revision && revision != tx.Revision())
            {
                throw new ConflictException("The registry changed. Repeat discovery.");
            }
            if (!replace)
            {
                tx.Execute("INSERT INTO services(id,endpoint) VALUES ($p0,$p1)", source, service.Endpoint.Address.AbsoluteUri);
            }

            if (tx.Execute("UPDATE services SET discovered=$p0 WHERE id=$p1 AND endpoint=$p2",
                _clock.GetUtcNow().ToUnixTimeMilliseconds(), source, service.Endpoint.Address.AbsoluteUri) != 1)
            {
                throw new ConflictException("The registration changed during discovery.");
            }
            tx.Execute("INSERT OR REPLACE INTO secrets VALUES ($p0,$p1)", source, encrypted);
            var binding = service.Binding == null ? null : JsonSerializer.Serialize(service.Binding);
            if (binding != null && binding.Contains(key.Value, StringComparison.Ordinal))
            {
                throw new ConflictException("Keep credentials out of operation definitions.");
            }
            var priorBinding = tx.Query("SELECT binding FROM services WHERE id=$p0",
                row => row["binding"] as string, source).Single();
            if (priorBinding == null ? binding != null :
                service.Binding == null || !JsonSerializer.Deserialize<RestBinding>(priorBinding)!.Matches(service.Binding))
            {
                if (replace && (priorBinding == null || binding == null))
                {
                    throw new ConflictException("Cannot change a service transport.");
                }
                tx.Execute("DELETE FROM tools WHERE source=$p0", source);
                tx.Execute("UPDATE services SET binding=$p0,binding_id=lower(hex(randomblob(16))) WHERE id=$p1", binding, source);
            }
            tx.Execute("""
                UPDATE catalog_checks SET ticket=NULL,attempted=NULL,succeeded=NULL,failed=0,
                    differences=NULL,observed=NULL,due=0 WHERE source=$p0
                """, source);
            var prior = tx.Query("SELECT name, schema FROM tools WHERE source=$p0",
                r => (Name: r.GetString(0), Schema: r.GetString(1)), source);
            foreach (var old in prior)
            {
                if (!tools.Any(t => t.Id.Name.Value == old.Name && t.Schema == old.Schema))
                {
                    // Foreign key cascade revokes old grants on removal or schema drift.
                    tx.Execute("DELETE FROM tools WHERE source=$p0 AND name=$p1", source, old.Name);
                }
            }

            foreach (var tool in tools)
            {
                tx.Execute("""
                    INSERT INTO tools(source,name,description,schema,parameters,required) VALUES ($p0,$p1,$p2,$p3,$p4,$p5)
                    ON CONFLICT(source,name) DO UPDATE SET description=excluded.description
                    """, source, tool.Id.Name.Value, tool.Description, tool.Schema,
                    Encode(tool.Parameters), Encode(tool.Required));
                if (tool.MandatoryReview)
                {
                    tx.Execute("UPDATE tools SET review=1 WHERE source=$p0 AND name=$p1", source, tool.Id.Name.Value);
                }
            }
        });
    }

    /// <inheritdoc/>
    public void Suspend(AgentId agent, bool suspended) =>
        UpdateAgent(agent, "UPDATE agents SET suspended=$p1 WHERE id=$p0", suspended);

    /// <inheritdoc/>
    public void Rotate(AgentId agent, string digest) =>
        UpdateAgent(agent, """
            UPDATE agents SET digest=$p1,credential=lower(hex(randomblob(16))),last_used=NULL,
                previous_id=NULL,previous_digest=NULL,previous_used=NULL,retire_at=NULL WHERE id=$p0
            """, digest);

    private void UpdateAgent(AgentId agent, string statement, object value)
    {
        ArgumentNullException.ThrowIfNull(agent);
        var action = value is bool suspended ? suspended ? "Suspend agent" : "Resume agent" : "Rotate token";
        Write(action, agent.Value, tx =>
        {
            if (tx.Execute(statement, agent.Value, value) == 0)
            {
                throw new ConflictException("Unknown agent.");
            }
        });
    }

    /// <inheritdoc/>
    public void RegisterOperator(OperatorAccount account, string digest)
    {
        ArgumentNullException.ThrowIfNull(account);
        Write($"Create {account.Permission}", account.Id.Value, tx =>
            tx.Execute("INSERT INTO operators VALUES ($p0,$p1,$p2,lower(hex(randomblob(16))))", account.Id.Value, digest, account.Permission));
    }

    /// <inheritdoc/>
    public void RevokeOperator(OperatorId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        Write("Revoke operator", id.Value, tx =>
    {
        if (_actor.Name == id.Value || tx.Execute("DELETE FROM operators WHERE id=$p0", id.Value) == 0)
        {
            throw new ConflictException("Choose another active operator.");
        }
    });
    }

    /// <inheritdoc/>
    public OperatorAccount? FindOperator(string digest)
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT id,permission,registration FROM operators WHERE digest=$p0", ReadOperator, digest).SingleOrDefault();
    }

    /// <inheritdoc/>
    public ImmutableArray<OperatorAccount> Operators()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT id,permission,registration FROM operators ORDER BY id", ReadOperator);
    }

    /// <inheritdoc/>
    public ImmutableArray<Change> Changes()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("SELECT at,actor,action,target,review_evidence FROM changes ORDER BY id DESC LIMIT 200",
            r => new Change(DateTimeOffset.Parse((string)r["at"]), (string)r["actor"], (string)r["action"],
                (string)r["target"])
            {
                Review = r["review_evidence"] is string json ? JsonSerializer.Deserialize<ReviewEvidence>(json) : null
            });
    }

    private static OperatorAccount ReadOperator(SqliteDataReader row) => new(new(row.GetString(0)), row.GetString(1))
    { Registration = (string)row["registration"] };

    /// <inheritdoc/>
    public void Review(ToolId tool, bool required, ImmutableArray<ParameterName> projection = default)
    {
        ArgumentNullException.ThrowIfNull(tool);
        Write(required ? "Require approval" : "Disable approval", tool.Qualified, tx =>
        {
            var mapping = tx.Query("SELECT binding FROM services WHERE id=$p0",
                row => row["binding"] as string, tool.Source.Value).SingleOrDefault();
            if (!required && mapping != null && JsonSerializer.Deserialize<RestBinding>(mapping)!.Writes)
            {
                throw new ConflictException("This operation always requires review.");
            }
            if (!projection.IsDefault && mapping != null)
            {
                throw new ConflictException("Reimport the operation to change selected fields.");
            }
            if (tx.Execute("UPDATE tools SET review=$p0,projection=COALESCE($p3,projection) WHERE source=$p1 AND name=$p2",
                required, tool.Source.Value, tool.Name.Value, projection.IsDefault ? null : Encode(projection)) == 0)
            {
                throw new ConflictException("Unknown tool.");
            }
        }, edits: [new(null, tool, null, [], null, required)]);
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
            """, r => new OperatorAlerts(Convert.ToInt32(r["pending"]), Convert.ToInt32(r["expiring"]),
            Convert.ToInt32(r["open"])), now.ToUnixTimeMilliseconds(), tx.Revision(),
            now.Add(OperatorAlerts.Reminder).ToUnixTimeMilliseconds()).Single();
    }

    /// <inheritdoc/>
    public ImmutableArray<Approval> Waiting(bool expiring)
    {
        var deadline = _clock.GetUtcNow().Add(OperatorAlerts.Reminder);
        return [.. ActiveReviews().Where(a => a.Status == "Waiting" && (!expiring || a.Expires <= deadline))
            .OrderBy(a => a.Expires)];
    }

    private ImmutableArray<Approval> ReadApprovals(bool active)
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query("""
            SELECT *, CASE WHEN status IN ('Approved','Waiting') AND (expires<=$p0 OR revision<>$p1)
                THEN 'Expired' ELSE status END AS current_state
            FROM approvals WHERE $p2=0 OR (revision=$p1 AND expires>$p0 AND status IN ('Approved','Waiting'))
            ORDER BY rowid DESC LIMIT CASE WHEN $p2=0 THEN 200 ELSE -1 END
            """, r => new Approval((string)r["id"], (string)r["agent"], (string)r["tool"], (string)r["project"],
            (string)r["fields"], DateTimeOffset.FromUnixTimeMilliseconds((long)r["expires"]),
            (string)r["current_state"], r["reviewer"] as string, r["reason"] as string),
            _clock.GetUtcNow().ToUnixTimeMilliseconds(), tx.Revision(), active);
    }

    /// <inheritdoc/>
    public void Decide(Guid id, bool approve, string reason)
    {
        if (reason is not ("Verified" or "Scheduled change" or "Outside scope" or "Insufficient evidence"))
        {
            throw new ArgumentException("Select a review reason.");
        }
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        if (tx.Execute("""
            UPDATE approvals SET status=$p0,reviewer=$p1,reason=$p2,decided=$p3
            WHERE id=$p4 AND status='Waiting' AND expires>$p3 AND revision=$p5
            """, approve ? "Approved" : "Rejected", _actor.Name, reason, _clock.GetUtcNow().ToUnixTimeMilliseconds(),
            id.ToString("N"), tx.Revision()) != 1)
        {
            throw new ConflictException("This request is no longer waiting.");
        }
        tx.Commit();
    }

    /// <inheritdoc/>
    public void Budget(AgentId agent, int limit)
    {
        ArgumentNullException.ThrowIfNull(agent);
        SetLimit("Agent budget", agent.Value, limit, "UPDATE agents SET budget=$p0 WHERE id=$p1");
    }

    /// <inheritdoc/>
    public void Capacity(SourceId source, int limit)
    {
        ArgumentNullException.ThrowIfNull(source);
        SetLimit("Service capacity", source.Value, limit, "UPDATE services SET capacity=$p0 WHERE id=$p1");
    }

    private void SetLimit(string action, string id, int limit, string sql)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        Write(action, id, tx =>
        {
            if (tx.Execute(sql, limit, id) == 0)
            {
                throw new ConflictException("Unknown target.");
            }
        });
    }

    /// <inheritdoc/>
    public void Disable(SourceId source, bool disabled)
    {
        ArgumentNullException.ThrowIfNull(source);
        Write(disabled ? "Suspend service" : "Resume service", source.Value, tx =>
        {
            if (tx.Execute("UPDATE services SET disabled=$p0 WHERE id=$p1", disabled, source.Value) != 1)
            {
                throw new ConflictException("Unknown service.");
            }
        });
    }

    /// <inheritdoc/>
    public void Disconnect(SourceId source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Write("Remove service", source.Value, tx =>
        {
            tx.Execute("DELETE FROM tools WHERE source=$p0", source.Value);
            tx.Execute("DELETE FROM secrets WHERE source=$p0", source.Value);
            tx.Execute("DELETE FROM services WHERE id=$p0", source.Value);
        });
    }

    /// <inheritdoc/>
    public long Publish(PolicyDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var target = string.Join(", ", draft.Edits.Select(edit => edit.Target));
        var checks = draft.Preview.Checks;
        if (checks.Any(check => check.Required && !check.Passed))
        {
            throw new ConflictException("Required policy tests failed. Correct and compare the draft again.");
        }
        foreach (var check in checks)
        {
            target += $" | {check.Name} v{check.Version} {(check.Passed ? "pass" : "fail")}";
        }
        if (draft.Preview.Proposal is { } saved)
            target += $" | proposal {saved.Id:N} v{saved.Version}";
        if (draft.Preview.Proposal?.Author is string author)
            target += $" | submitted by {author}";
        return Write("Publish policy", target, tx =>
        {
            var now = _clock.GetUtcNow();
            var suites = tx.Query("SELECT name,version FROM current_suites ORDER BY name",
                r => (r.GetString(0), r.GetInt64(1)));
            if (!suites.SequenceEqual(checks.Select(c => (c.Name, c.Version))))
            {
                throw new ConflictException("Policy tests changed. Compare the draft again.");
            }
            var active = tx.Query("""
                SELECT id FROM approvals WHERE revision=$p0 AND expires>$p1 AND status IN ('Approved','Waiting')
                ORDER BY rowid DESC
                """, r => r.GetString(0), draft.Before.Revision, now.ToUnixTimeMilliseconds());
            if (draft.Before.Revision != tx.Revision() || draft.Preview.Until <= now ||
                !active.SequenceEqual(draft.Preview.Approvals))
            {
                throw new ConflictException("Permissions or pending approvals changed. Review again.");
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
                    tx.Execute("UPDATE tools SET review=$p0 WHERE source=$p1 AND name=$p2",
                        edit.Enabled, edit.Tool!.Source.Value, edit.Tool.Name.Value);
                }
                else if (!edit.Enabled)
                {
                    tx.Execute("DELETE FROM grants WHERE role=$p0 AND source=$p1 AND tool=$p2",
                        edit.Role.Value, edit.Tool!.Source.Value, edit.Tool.Name.Value);
                }
                else
                {
                    SaveGrant(tx, draft.After.Grants.Single(g => g.Role == edit.Role && g.Tool.Id == edit.Tool));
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
            r => new PolicySuite((string)r["name"], (long)r["version"], (long)r["required"] != 0,
                JsonSerializer.Deserialize<ImmutableArray<PolicyCase>>((string)r["examples"])));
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
        if (current == 0 && tx.Query("SELECT count(*) FROM current_suites", r => r.GetInt32(0)).Single() >= maxSuites)
        {
            throw new ConflictException("Update one of the existing 20 suites.");
        }
        var saved = suite with { Version = current + 1 };
        tx.Execute("INSERT INTO policy_suites VALUES ($p0,$p1,$p2,$p3,$p4,$p5)",
            saved.Name, saved.Version, saved.Required, examples, _actor.Name, _clock.GetUtcNow().ToUnixTimeMilliseconds());
        tx.Commit();
        return saved;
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
                r["differences"] is string json ? JsonSerializer.Deserialize<CatalogChange[]>(json)! : [],
                r["observed"] as long?), source.Value).SingleOrDefault() ?? new(0, null, null, false, [], null);
    }

    /// <inheritdoc/>
    public void Schedule(SourceId source, int minutes)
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
        if (tx.Execute("""
            INSERT INTO catalog_checks(source,minutes,due,actor)
                SELECT id,$p1,0,$p2 FROM services WHERE id=$p0 AND binding IS NULL
            ON CONFLICT(source) DO UPDATE SET minutes=$p1,due=0,actor=$p2,ticket=NULL
            """, source.Value, minutes, _actor.Name) != 1)
        {
            throw new ConflictException("Select a registered MCP service.");
        }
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
            WHERE minutes>0 AND disabled=0 AND binding IS NULL AND due<=$p0 ORDER BY due,source LIMIT 1
            """, r => (Source: r.GetString(0), Minutes: r.GetInt32(1)), now.ToUnixTimeMilliseconds());
        if (item.IsEmpty)
        {
            return null;
        }
        var (source, minutes) = item[0];
        var job = new CatalogJob(new(source), tx.Revision(), Guid.NewGuid().ToString("N"));
        tx.Execute("UPDATE catalog_checks SET attempted=$p0,due=$p1,ticket=$p2 WHERE source=$p3",
            now.ToUnixTimeMilliseconds(), now.AddMinutes(minutes).ToUnixTimeMilliseconds(), job.Ticket, source);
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
            tx.Execute("UPDATE catalog_checks SET failed=1,ticket=NULL WHERE source=$p0 AND ticket=$p1",
                job.Source.Value, job.Ticket);
        }
        else
        {
            tx.Execute("""
                UPDATE catalog_checks SET failed=0,succeeded=$p2,differences=$p3,observed=$p4,ticket=NULL
                WHERE source=$p0 AND ticket=$p1
                """, job.Source.Value, job.Ticket, _clock.GetUtcNow().ToUnixTimeMilliseconds(), json, job.Revision);
        }
        tx.Commit();
    }

    /// <inheritdoc/>
    public void StartHandover(AgentId agent, HandoverWindow window, string digest)
    {
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentException.ThrowIfNullOrWhiteSpace(digest);
        var id = Guid.NewGuid().ToString("N");
        Write("Start token handover", $"{agent.Value}/{id} until {window.Until:O}", tx =>
        {
            var now = _clock.GetUtcNow();
            window.Validate(now);
            if (tx.Execute("""
                UPDATE agents SET previous_id=credential,previous_digest=digest,previous_used=last_used,
                    retire_at=$p1,credential=$p2,digest=$p3,last_used=NULL
                WHERE id=$p0 AND (retire_at IS NULL OR retire_at<=$p4)
                """, agent.Value, window.Until.ToUnixTimeMilliseconds(), id, digest, now.ToUnixTimeMilliseconds()) != 1)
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
            SELECT credential, last_used, previous_id, previous_used, retire_at FROM agents WHERE id=$p0
            """, r => r["retire_at"] is long until && until > now
                ? new CredentialActivity((string)r["credential"], r["last_used"] as long?,
                    (string)r["previous_id"], r["previous_used"] as long?, until)
                : new CredentialActivity((string)r["credential"], r["last_used"] as long?, null, null, null),
            agent.Value).SingleOrDefault() ?? throw new ConflictException("Unknown agent.");
    }

    /// <inheritdoc/>
    public void CloseHandover(AgentId agent, Guid current, bool cancel)
    {
        ArgumentNullException.ThrowIfNull(agent);
        Write(cancel ? "Cancel token handover" : "Finish token handover", $"{agent.Value}/{current:N}", tx =>
        {
            if (tx.Execute("""
                UPDATE agents SET credential=CASE WHEN $p3 THEN previous_id ELSE credential END,
                    digest=CASE WHEN $p3 THEN previous_digest ELSE digest END,
                    last_used=CASE WHEN $p3 THEN previous_used ELSE last_used END,
                    previous_id=NULL,previous_digest=NULL,previous_used=NULL,retire_at=NULL
                WHERE id=$p0 AND credential=$p1 AND retire_at>$p2
                """, agent.Value, current.ToString("N"), _clock.GetUtcNow().ToUnixTimeMilliseconds(), cancel) != 1)
            {
                throw new ConflictException("This handover is no longer active.");
            }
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
        var state = Read(tx);
        var from = state.AsOf.AddDays(-days);
        var coverage = tx.Query("SELECT since FROM attribution_coverage",
            r => DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(0))).Single();
        var rows = tx.Query("""
            WITH identifiers(version,started) AS (
                SELECT assignment_version,started FROM calls WHERE allowed=1 AND started BETWEEN $p0 AND $p1
                UNION ALL
                SELECT grant_version,started FROM calls WHERE allowed=1 AND started BETWEEN $p0 AND $p1
            )
            SELECT version,count(*) AS total,max(started) AS latest FROM identifiers GROUP BY version
            """, r => (Version: r["version"] as string,
                Usage: new AccessUse((long)r["total"], DateTimeOffset.Parse((string)r["latest"], CultureInfo.InvariantCulture))),
            from.ToString("O", CultureInfo.InvariantCulture), state.AsOf.ToString("O", CultureInfo.InvariantCulture));
        return AccessReport.Create(state, from, coverage, rows.Any(r => r.Version == null),
            rows.Where(r => r.Version != null).ToDictionary(r => r.Version!, r => r.Usage));
    }

    /// <inheritdoc/>
    public PolicyWorkspace Workspace()
    {
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return Workspace(tx);
    }

    private PolicyWorkspace Workspace(SqliteTransaction tx)
    {
        var ids = tx.Query("""
            SELECT 'agent/'||id,registration FROM agents
            UNION ALL SELECT 'tool/'||source||'__'||name,registration FROM tools
            UNION ALL SELECT 'controls/'||source||'__'||name,controls FROM tools
            """, r => (Key: r.GetString(0), Value: r.GetString(1)));
        var revisions = tx.Query("SELECT target,revision FROM target_revisions", r => (Key: r.GetString(0), Value: r.GetInt64(1)));
        return new(Read(tx), ids.ToImmutableDictionary(p => p.Key, p => p.Value),
            revisions.ToImmutableDictionary(p => p.Key, p => p.Value));
    }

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
        return tx.Query("SELECT name,version,role,author,revision FROM role_baselines ORDER BY name,version DESC",
            r => new BaselineVersion((string)r["name"], (long)r["version"], (string)r["role"], (string)r["author"], (long)r["revision"]));
    }

    /// <inheritdoc/>
    public RoleBaseline Pin(string name, RoleId role, long revision, long replace)
    {
        ArgumentNullException.ThrowIfNull(role);
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var current = LatestBaseline(tx, name);
        if (revision != tx.Revision() || current != replace || (replace != 0 && ReadBaseline(tx, name, replace).Role != role))
            throw new ConflictException("Refresh the role and confirm the current baseline before replacing it.");
        var baseline = RoleBaseline.Pin(Workspace(tx), name, current + 1, role, _actor.Name);
        tx.Execute("INSERT INTO role_baselines VALUES ($p0,$p1,$p2,$p3,$p4,$p5)",
            name, baseline.Version, role.Value, _actor.Name, revision, JsonSerializer.Serialize(baseline));
        tx.Commit();
        return baseline;
    }

    private static long LatestBaseline(SqliteTransaction tx, string name) =>
        tx.Query("SELECT COALESCE(MAX(version),0) FROM role_baselines WHERE name=$p0", r => r.GetInt64(0), name).Single();

    private static RoleBaseline ReadBaseline(SqliteTransaction tx, string name, long version) =>
        tx.Query("SELECT detail FROM role_baselines WHERE name=$p0 AND version=$p1",
            r => JsonSerializer.Deserialize<RoleBaseline>(r.GetString(0))!, name, version).SingleOrDefault()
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
            SELECT DISTINCT c.id,c.actor FROM target_revisions t JOIN changes c ON c.id=t.revision
            WHERE t.target LIKE 'control/%' OR substr(t.target,1,length($p0))=$p0
            """, r => (Revision: r.GetInt64(0), Actor: r.GetString(1)), $"grant/{baseline.Role.Value}/")
            .ToDictionary(x => x.Revision, x => x.Actor);
        var exceptions = tx.Query("SELECT target,detail FROM baseline_exceptions WHERE name=$p0 AND version=$p1",
            r => (Key: r.GetString(0), Value: JsonSerializer.Deserialize<DriftException>(r.GetString(1))!), name, version)
            .ToDictionary(x => x.Key, x => x.Value);
        return new(baseline, live.Directory.Revision, version == LatestBaseline(tx, name),
            [.. changes.Select(d => d with
            {
                Actor = authors.GetValueOrDefault(d.Revision),
                Exception = exceptions.TryGetValue(d.Observed.Edit.Key, out var item) &&
                    item.Until > live.Directory.AsOf && item.Observed.Matches(d.Observed) ? item : null
            })]);
    }

    /// <inheritdoc/>
    public void Except(string name, long version, long revision, string key, string reason, DateTimeOffset until)
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var report = CompareRole(tx, name, version);
        var diff = report.Differences.SingleOrDefault(d => d.Observed.Edit.Key == key);
        if (!report.Current || report.Revision != revision || diff == null || diff.Exception != null)
            throw new ConflictException("Compare the current role again.");
        var item = DriftException.Create(_actor.Name, reason, until, _clock.GetUtcNow(), diff.Observed);
        tx.Execute("INSERT OR REPLACE INTO baseline_exceptions VALUES ($p0,$p1,$p2,$p3)",
            name, version, key, JsonSerializer.Serialize(item));
        tx.Commit();
    }

    private void VerifyCorrections(SqliteTransaction tx, ImmutableArray<PolicyEdit> edits)
    {
        var corrections = edits.Where(e => e.Correction != null).GroupBy(e => (e.Correction!.Name, e.Correction.Version));
        foreach (var group in corrections)
        {
            var report = CompareRole(tx, group.Key.Name, group.Key.Version);
            if (!report.Current || group.Any(edit => !report.Differences.Any(d =>
                d.CanCorrect && edit.Correction!.Observed.Matches(d.Observed))))
                throw new ConflictException("The baseline, exception or permission changed. Compare again.");
        }
    }

    private long Write(string action, string target, Action<SqliteTransaction> change,
        ReviewEvidence? review = null, ImmutableArray<PolicyEdit> edits = default, ProposalReference? proposal = null)
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            var before = edits.IsDefaultOrEmpty ? null : Workspace(tx);
            change(tx);
            if (!edits.IsDefaultOrEmpty)
            {
                var now = _clock.GetUtcNow();
                foreach (var edit in edits)
                    edit.ValidateDeadline(now);
            }
            tx.Execute("INSERT INTO changes(at,actor,action,target,review_evidence) VALUES ($p0,$p1,$p2,$p3,$p4)",
                _clock.GetUtcNow().ToString("O"), _actor.Name, action, target,
                review == null ? null : JsonSerializer.Serialize(review));
            var revision = tx.Revision();
            if (proposal?.Author != null)
                tx.Execute("""
                    INSERT INTO proposal_activity(proposal,version,author,actor,action,at,revision)
                    VALUES ($p0,$p1,$p2,$p3,'Published',$p4,$p5)
                    """, proposal.Id.ToString("N"), proposal.Version, proposal.Author, _actor.Name,
                    _clock.GetUtcNow().ToUnixTimeMilliseconds(), revision);
            if (before != null)
            {
                foreach (var edit in edits)
                    tx.Execute("INSERT OR REPLACE INTO target_revisions VALUES ($p0,$p1)", edit.Key, revision);
                PolicyJournal.Record(tx, revision, before, Workspace(tx), edits);
            }
            tx.Commit();
            return revision;
        }
        catch (SqliteException error) when (error.SqliteErrorCode == CONSTRAINT)
        {
            throw new ConflictException("Duplicate registration or missing dependency.");
        }
    }

    private static Usage ReadUsage(SqliteDataReader row)
    {
        const int usedColumn = 2;
        return new(row.GetString(0), row.GetInt32(1), row.GetInt32(usedColumn));
    }

    private static DateTimeOffset? Expiry(SqliteDataReader row) =>
        row["expires"] is long value ? DateTimeOffset.FromUnixTimeMilliseconds(value) : null;

    private static ToolDefinition ReadTool(SqliteDataReader row) =>
        new(new(new((string)row["source"]), new((string)row["name"])),
            (string)row["description"], (string)row["schema"],
            Decode((string)row["parameters"]), Decode((string)row["required"]))
        { Projection = Decode((string)row["projection"]), Review = (long)row["review"] != 0 };

    private static ImmutableArray<ParameterName> Decode(string fields) =>
        [.. JsonSerializer.Deserialize<string[]>(fields)!.Select(name => new ParameterName(name))];

    private static string Encode(ImmutableArray<ParameterName> fields) =>
        JsonSerializer.Serialize(fields.Select(p => p.Value));

    private readonly ICurrentOperator _actor;
    private readonly TimeProvider _clock;
    private const int CONSTRAINT = 19;
    private readonly IDatabase _database;
    private readonly IDataProtector _protection;
}
