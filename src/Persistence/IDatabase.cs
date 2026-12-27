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
    /// Serializes short write transactions within this database instance.
    /// </summary>
    Lock Writer { get; }
}
