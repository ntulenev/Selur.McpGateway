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
    /// Applies a store operation with revision and reversal evidence in one session.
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
    internal long Mutate(
        string action,
        string target,
        Action<IStorageTransaction> change,
        ReviewEvidence? review = null,
        ImmutableArray<PolicyEdit> edits = default,
        ProposalReference? proposal = null,
        DirectPolicyWrite? direct = null) =>
        Write(action, target, tx => change(new SqliteSession(tx)),
            review, edits, proposal, direct);

    /// <summary>
    /// Records a changed limit or suspension flag after checking the revision.
    /// </summary>
    /// <param name="action">
    /// The recorded change type.
    /// </param>
    /// <param name="id">
    /// The affected registration.
    /// </param>
    /// <param name="value">
    /// The nonnegative integer stored for this registration setting.
    /// </param>
    /// <param name="query">
    /// The store's query for the current value by registration name.
    /// </param>
    /// <param name="sql">
    /// The store's parameterized update.
    /// </param>
    /// <param name="revision">
    /// The observed revision of the affected directory.
    /// </param>
    void SetRegistrationValue(
        string action,
        string id,
        int value,
        string query,
        string sql,
        long? revision = null);
}
