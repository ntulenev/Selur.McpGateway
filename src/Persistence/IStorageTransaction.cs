using System.Collections.Immutable;
using System.Data.Common;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Executes commands against one snapshot. Disposal rolls back uncommitted changes.
/// </summary>
internal interface IStorageTransaction : IDisposable
{
    /// <summary>
    /// Executes a statement and returns the affected row count.
    /// </summary>
    /// <param name="sql">
    /// A constant statement with numbered parameters.
    /// </param>
    /// <param name="values">
    /// Values in placeholder order.
    /// </param>
    int Execute(
        string sql,
        params object?[] values);

    /// <summary>
    /// Materializes a query before closing its reader.
    /// </summary>
    /// <param name="sql">
    /// The parameterized query.
    /// </param>
    /// <param name="read">
    /// Maps a row to an immutable result.
    /// </param>
    /// <param name="values">
    /// Parameters in placeholder order.
    /// </param>
    ImmutableArray<T> Query<T>(
        string sql,
        Func<DbDataReader, T> read,
        params object?[] values);

    /// <summary>
    /// Makes all changes in the transaction durable together.
    /// </summary>
    void Commit();
}
