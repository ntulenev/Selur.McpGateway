using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Checks optimistic concurrency against the transaction's directory revision.
/// </summary>
internal static class Sql
{
    /// <summary>
    /// Reads the latest committed administrative revision.
    /// </summary>
    /// <param name="transaction">
    /// The current transaction.
    /// </param>
    internal static long Revision(this IStorageTransaction transaction) =>
        transaction.Query("SELECT COALESCE(MAX(id),0) FROM changes",
            r => r.GetInt64(0)).Single();

    /// <summary>
    /// Checks the revision before a change to an existing registration.
    /// </summary>
    /// <param name="transaction">
    /// The transaction that will apply the change.
    /// </param>
    /// <param name="revision">
    /// The revision observed by the editor, if supplied.
    /// </param>
    internal static void RequireRevision(
        this IStorageTransaction transaction,
        long? revision)
    {
        if (revision.HasValue && transaction.Revision() != revision)
            throw new ConflictException(
                "Directory changed. Refresh and review the current registration.");
    }
}
