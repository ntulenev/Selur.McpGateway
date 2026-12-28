using System.Collections.Immutable;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class RecordingWriter : IRegistryWriter
{
    public long Write(
        string action,
        string target,
        Action<SqliteTransaction> change,
        ReviewEvidence? review = null,
        ImmutableArray<PolicyEdit> edits = default,
        ProposalReference? proposal = null,
        DirectPolicyWrite? direct = null)
    {
        // Only the transaction coordinator may execute the SQL callback.
        Writes.Add((action, target));
        Review = review;
        Edits = edits;
        Proposal = proposal;
        Direct = direct;
        return Writes.Count;
    }

    public void SetRegistrationValue(
        string action, string id, int value, string query, string sql, long? revision = null) =>
        Settings.Add((action, id, value, revision));

    internal List<(string Action, string Target)> Writes { get; } = [];
    internal List<(string Action, string Id, int Value, long? Revision)> Settings { get; } = [];
    internal ReviewEvidence? Review { get; private set; }
    internal ImmutableArray<PolicyEdit> Edits { get; private set; }
    internal ProposalReference? Proposal { get; private set; }
    internal DirectPolicyWrite? Direct { get; private set; }
}
