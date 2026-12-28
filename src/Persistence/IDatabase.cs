using Microsoft.Data.Sqlite;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Provides a SQLite connection with the gateway schema installed.
/// </summary>
public interface IDatabase
{
    /// <summary>
    /// Opens a connection owned by the caller.
    /// </summary>
    SqliteConnection Open();

    /// <summary>
    /// Starts a transaction that owns its connection until disposal.
    /// </summary>
    /// <param name="deferred">
    /// Whether to defer the write lock for a read operation.
    /// </param>
    internal IStorageTransaction Begin(bool deferred = false) =>
        new SqliteSession(Open(), deferred);

    /// <summary>
    /// Serializes short write transactions within this database instance.
    /// </summary>
    Lock Writer { get; }
}
