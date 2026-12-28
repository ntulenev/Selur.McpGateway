using System.Collections.Immutable;

using Microsoft.Data.Sqlite;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Binds positional values to parameterized statements on the current transaction.
/// </summary>
internal static class Sql
{
    /// <summary>
    /// Executes a statement and returns the affected row count.
    /// </summary>
    /// <param name="transaction">
    /// The owning transaction.
    /// </param>
    /// <param name="sql">
    /// A constant statement with numbered parameters.
    /// </param>
    /// <param name="values">
    /// Values in placeholder order.
    /// </param>
    internal static int Execute(
        this SqliteTransaction transaction,
        string sql,
        params object?[] values)
    {
        using var command = Create(transaction, sql, values);
        return command.ExecuteNonQuery();
    }

    /// <summary>
    /// Materializes a query before closing its reader.
    /// </summary>
    /// <param name="transaction">
    /// The owning transaction.
    /// </param>
    /// <param name="sql">
    /// The parameterized query.
    /// </param>
    /// <param name="read">
    /// Maps a row to an immutable result.
    /// </param>
    /// <param name="values">
    /// Parameters in placeholder order.
    /// </param>
    internal static ImmutableArray<T> Query<T>(
        this SqliteTransaction transaction,
        string sql,
        Func<SqliteDataReader, T> read,
        params object?[] values)
    {
        using var command = Create(transaction, sql, values);
        using var reader = command.ExecuteReader();
        var rows = ImmutableArray.CreateBuilder<T>();
        while (reader.Read())
        {
            rows.Add(read(reader));
        }

        return rows.ToImmutable();
    }

    private static SqliteCommand Create(
        SqliteTransaction transaction,
        string sql,
        object?[] values)
    {
        var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        for (var i = 0; i < values.Length; i++)
        {
            command.Parameters.AddWithValue($"$p{i}", values[i] ?? DBNull.Value);
        }

        return command;
    }

    /// <summary>
    /// Reads the latest committed administrative revision.
    /// </summary>
    /// <param name="transaction">
    /// The current transaction.
    /// </param>
    internal static long Revision(this SqliteTransaction transaction) =>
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
        this SqliteTransaction transaction,
        long? revision)
    {
        if (revision.HasValue && transaction.Revision() != revision)
            throw new ConflictException(
                "Directory changed. Refresh and review the current registration.");
    }
}
