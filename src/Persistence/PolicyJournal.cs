using System.Collections.Immutable;
using System.Globalization;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Retains versioned administrative edits in the policy write transaction.
/// </summary>
internal static class PolicyJournal
{
    /// <summary>
    /// Records the values actually persisted by SQLite.
    /// </summary>
    /// <param name="tx">
    /// The transaction that wrote the policy.
    /// </param>
    /// <param name="revision">
    /// The new change reference.
    /// </param>
    /// <param name="before">
    /// The prior workspace.
    /// </param>
    /// <param name="after">
    /// The updated workspace.
    /// </param>
    /// <param name="edits">
    /// The affected policy targets.
    /// </param>
    internal static void Record(
        SqliteTransaction tx,
        long revision,
        PolicyWorkspace before,
        PolicyWorkspace after,
        ImmutableArray<PolicyEdit> edits)
    {
        foreach (var edit in edits)
        {
            var delta = new PolicyDelta(before.Capture(edit), after.Capture(edit));
            tx.Execute("INSERT INTO policy_history VALUES ($p0,$p1,$p2,$p3,$p4,$p5,$p6)",
                revision, edit.Key,
                edit.Assignment?.Agent.Value,
                edit.Assignment?.Role.Value ?? edit.Role?.Value,
                edit.Tool?.Qualified, delta.After.Version?.Value,
                PolicyJson.Serialize(delta));
        }
    }

    /// <summary>
    /// Searches a page of changes and attaches every edit in each matching revision.
    /// </summary>
    /// <param name="tx">
    /// The consistent read transaction.
    /// </param>
    /// <param name="query">
    /// The cursor and filters.
    /// </param>
    internal static ImmutableArray<PolicyRevision> Search(
        SqliteTransaction tx,
        HistoryQuery query)
    {
        const int pageSize = 25;
        var page = tx.Query("""
            SELECT * FROM changes c WHERE ($p0 IS NULL
            OR c.id<$p0) AND ($p1 IS NULL OR c.id=$p1)
            AND ($p2 IS NULL OR actor=$p2)
            AND (($p3 IS NULL AND $p4 IS NULL AND $p5 IS NULL AND $p6 IS NULL) OR EXISTS(
              SELECT 1 FROM policy_history h WHERE h.revision=c.id
              AND ($p3 IS NULL OR agent=$p3)
              AND ($p4 IS NULL OR role=$p4) AND ($p5 IS NULL
              OR tool=$p5) AND ($p6 IS NULL OR version=$p6)))
            ORDER BY c.id DESC LIMIT $p7
            """, r => new PolicyRevision((long)r["id"], new Change(
                DateTimeOffset.Parse((string)r["at"],
                    CultureInfo.InvariantCulture), (string)r["actor"],
                (string)r["action"], (string)r["target"])
        {
            Review = r["review_evidence"] is string json
                ? PolicyJson.Deserialize<ReviewEvidence>(json) : null
        }, []), query.Before, query.Revision, query.Actor, query.Agent,
            query.Role, query.Tool, query.Version, pageSize);
        return [.. page.Select(item => item with
        {
            Changes = tx.Query(
                "SELECT delta FROM policy_history WHERE revision=$p0 ORDER BY target",
                r => PolicyJson.Deserialize<PolicyDelta>(r.GetString(0)), item.Revision)
        })];
    }
}
