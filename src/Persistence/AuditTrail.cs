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
    public AuditTrail(IDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
    }

    /// <inheritdoc/>
    public void Append(CallRecord entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        tx.Execute("""
            INSERT INTO calls(started,agent,source,tool,allowed,outcome,duration,correlation)
            VALUES ($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7)
            """, entry.Timestamp.ToString("O", CultureInfo.InvariantCulture), entry.Agent.Value,
            entry.Tool?.Source.Value, entry.Tool?.Name.Value, entry.Allowed, entry.Outcome, entry.Duration.Ticks, entry.Correlation);
        tx.Commit();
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

    private const int LIMIT = 200;
    private readonly IDatabase _database;
}
