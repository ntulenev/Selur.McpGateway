using System.Collections.Immutable;
using System.Data.Common;

using Microsoft.Data.Sqlite;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Binds numbered parameters and materializes rows before releasing SQLite resources.
/// </summary>
internal sealed class SqliteSession : IStorageTransaction
{
    /// <summary>
    /// Opens a transaction and assumes ownership of the supplied connection.
    /// </summary>
    /// <param name="connection">
    /// The open database connection.
    /// </param>
    /// <param name="deferred">
    /// Whether SQLite can defer taking a write lock.
    /// </param>
    internal SqliteSession(SqliteConnection connection, bool deferred)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _ownedConnection = connection;
        try
        {
            _transaction = connection.BeginTransaction(deferred);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Borrows a transaction whose lifetime belongs to the calling writer.
    /// </summary>
    /// <param name="transaction">
    /// The transaction for the current mutation.
    /// </param>
    internal SqliteSession(SqliteTransaction transaction)
    {
        _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
    }

    /// <inheritdoc/>
    public int Execute(string sql, params object?[] values)
    {
        using var command = Create(sql, values);
        return command.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public ImmutableArray<T> Query<T>(
        string sql,
        Func<DbDataReader, T> read,
        params object?[] values)
    {
        using var command = Create(sql, values);
        using var reader = command.ExecuteReader();
        var rows = ImmutableArray.CreateBuilder<T>();
        while (reader.Read())
        {
            rows.Add(read(reader));
        }
        return rows.ToImmutable();
    }

    /// <inheritdoc/>
    public void Commit() => _transaction.Commit();

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_ownedConnection == null)
            return;

        try
        {
            _transaction.Dispose();
        }
        finally
        {
            _ownedConnection.Dispose();
        }
    }

    private SqliteCommand Create(string sql, object?[] values)
    {
        var command = _transaction.Connection!.CreateCommand();
        command.Transaction = _transaction;
        command.CommandText = sql;
        for (var i = 0; i < values.Length; i++)
        {
            command.Parameters.AddWithValue($"$p{i}", values[i] ?? DBNull.Value);
        }
        return command;
    }

    private readonly SqliteTransaction _transaction;
    private readonly SqliteConnection? _ownedConnection;
}
