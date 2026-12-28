using System.Collections.Immutable;
using System.Text.Json;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Materializes the directory and usage counters at one observation time.
/// </summary>
internal static class SnapshotReader
{
    /// <summary>
    /// Loads policy generations, registrations and rules at a single observation time.
    /// </summary>
    /// <param name="tx">
    /// The transaction that owns the snapshot.
    /// </param>
    /// <param name="now">
    /// The time used for policy and usage windows.
    /// </param>
    internal static PolicyWorkspace Workspace(SqliteTransaction tx, DateTimeOffset now)
    {
        var ids = tx.Query("""
            SELECT 'agent/'||id,registration FROM agents
            UNION ALL SELECT 'tool/'||source||'__'||name,registration FROM tools
            """, r => (Key: r.GetString(0), Value: new RegistrationId(r.GetString(1))));
        var controls = tx.Query("SELECT source||'__'||name,controls FROM tools",
            r => (Key: r.GetString(0), Value: new ControlVersion(r.GetString(1))));
        var revisions = tx.Query("SELECT target,revision FROM target_revisions",
            r => (Key: r.GetString(0), Value: r.GetInt64(1)));
        return new(Read(tx, now), ids.ToImmutableDictionary(p => p.Key, p => p.Value),
            controls.ToImmutableDictionary(p => p.Key, p => p.Value),
            revisions.ToImmutableDictionary(p => p.Key, p => p.Value));
    }

    /// <summary>
    /// Loads all rows from the same read transaction.
    /// </summary>
    /// <param name="tx">
    /// The transaction that owns the snapshot.
    /// </param>
    /// <param name="now">
    /// The time used for policy and usage windows.
    /// </param>
    internal static DirectorySnapshot Read(SqliteTransaction tx, DateTimeOffset now)
    {
        var agents = tx.Query("SELECT id FROM agents ORDER BY id",
            r => new AgentId(r.GetString(0)));
        var revision = tx.Revision();
        var services = tx.Query("SELECT id,endpoint,disabled,discovered,binding," +
            "binding_id FROM services ORDER BY id",
            r => new Service(new(r.GetString(0)), new(new Uri(r.GetString(1))))
            {
                BindingId = r["binding_id"] as string,
                Binding = r["binding"] is string json ?
                    JsonSerializer.Deserialize<RestBinding>(json) : null,
                Revision = revision,
                Disabled = (long)r["disabled"] != 0,
                Discovered = r["discovered"] is long value
                    ? DateTimeOffset.FromUnixTimeMilliseconds(value) : null
            });
        var bindings =
            services.Where(s => s.Binding?.Writes == true).Select(s => s.Id).ToHashSet();
        var tools = tx.Query("SELECT * FROM tools ORDER BY source, name", row =>
        {
            var tool = ReadTool(row);
            return bindings.Contains(tool.Id.Source)
                ? tool with { MandatoryReview = true, Review = true } : tool;
        });
        var assignments =
            tx.Query("SELECT * FROM assignments ORDER BY agent, role, project",
            r => new Assignment(new((string)r["agent"]),
                new((string)r["role"]), new((string)r["project"]))
            {
                Expires = Expiry(r),
                Version = r["version"] is string version
                ? new PermissionVersion(version) : null
            });
        var definitions = tools.ToDictionary(t => t.Id);
        var grants = tx.Query("SELECT * FROM grants ORDER BY role, source, tool", r =>
        {
            var id = new ToolId(new((string)r["source"]), new((string)r["tool"]));
            var rules = JsonSerializer.Deserialize<StoredRule[]>((string)r["rules"])!;
            return new Grant(new((string)r["role"]), definitions[id],
                rules.Select(p => ParameterRule.Restore(new(p.Name), [.. p.Values])),
                fromStorage: true)
            {
                Expires = Expiry(r),
                Version = r["version"] is string version
                ? new PermissionVersion(version) : null,
                Origin = r["origin"] as string
            };
        });
        var suspended = tx.Query("SELECT id FROM agents WHERE suspended=1",
            r => new AgentId(r.GetString(0)));
        var budgets = tx.Query("""
            SELECT a.id,a.budget,(SELECT count(*) FROM calls c
            WHERE c.agent=a.id AND c.allowed=1 AND c.started>$p0) FROM agents a
            """, ReadUsage, now.AddMinutes(-1).ToString("O"));
        var capacity = tx.Query("""
            SELECT s.id,s.capacity,(SELECT count(*) FROM calls c
            WHERE c.source=s.id AND c.outcome='Pending') FROM services s
            """, ReadUsage);
        return new(agents, services, tools, assignments, grants)
        {
            Budgets = budgets,
            Capacity = capacity,
            Suspended = suspended,
            Revision = revision,
            AsOf = now
        };
    }

    private static Usage ReadUsage(SqliteDataReader row)
    {
        const int usedColumn = 2;
        return new(row.GetString(0), row.GetInt32(1), row.GetInt32(usedColumn));
    }

    private static DateTimeOffset? Expiry(SqliteDataReader row) =>
        row["expires"] is long value ?
            DateTimeOffset.FromUnixTimeMilliseconds(value) : null;

    private static ToolDefinition ReadTool(SqliteDataReader row) =>
        new(new(new((string)row["source"]), new((string)row["name"])),
            (string)row["description"], (string)row["schema"],
            Decode((string)row["parameters"]), Decode((string)row["required"]))
        {
            Projection = Decode((string)row["projection"]),
            Review = (long)row["review"] != 0
        };

    private static ImmutableArray<ParameterName> Decode(string fields) =>
        [.. JsonSerializer.Deserialize<string[]>(fields)!
            .Select(name => new ParameterName(name))];
}
