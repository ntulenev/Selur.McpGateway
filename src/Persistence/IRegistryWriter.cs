using System.Collections.Immutable;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Commits directory changes and captures their audit evidence.
/// </summary>
public interface IRegistryWriter
{
    /// <summary>
    /// Commits a mutation together with revision and reversal evidence.
    /// </summary>
    /// <param name="action">
    /// The change type.
    /// </param>
    /// <param name="target">
    /// The affected registration or policy.
    /// </param>
    /// <param name="change">
    /// The transactional storage operation.
    /// </param>
    /// <param name="review">
    /// Optional evidence from an access review.
    /// </param>
    /// <param name="edits">
    /// The policy changes to capture in history.
    /// </param>
    /// <param name="proposal">
    /// A proposal consumed on publication.
    /// </param>
    /// <param name="direct">
    /// Conditions and settings for a single immediate policy change.
    /// </param>
    long Write(
        string action,
        string target,
        Action<SqliteTransaction> change,
        ReviewEvidence? review = null,
        ImmutableArray<PolicyEdit> edits = default,
        ProposalReference? proposal = null,
        DirectPolicyWrite? direct = null);

    /// <summary>
    /// Validates and records a quota or capacity change.
    /// </summary>
    /// <param name="action">
    /// The recorded change type.
    /// </param>
    /// <param name="id">
    /// The affected registration.
    /// </param>
    /// <param name="limit">
    /// The new bound or zero for no bound.
    /// </param>
    /// <param name="readLimit">
    /// The store's query for the current limit by registration name.
    /// </param>
    /// <param name="sql">
    /// The store's parameterized update.
    /// </param>
    /// <param name="revision">
    /// The observed revision of the affected directory.
    /// </param>
    void SetLimit(
        string action,
        string id,
        int limit,
        string readLimit,
        string sql,
        long? revision = null);
}
