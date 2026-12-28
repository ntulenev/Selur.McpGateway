using Microsoft.Data.Sqlite;

using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class ScriptedDatabase : IDatabase
{
    public SqliteConnection Open() => throw new InvalidOperationException("Unexpected SQLite connection.");

    IStorageTransaction IDatabase.Begin(bool deferred)
    {
        Assert.Equal(!deferred, Writer.IsHeldByCurrentThread);
        return Next.Dequeue();
    }

    internal ScriptedTransaction ExpectTransaction()
    {
        var transaction = new ScriptedTransaction();
        Next.Enqueue(transaction);
        return transaction;
    }

    public Lock Writer { get; } = new();
    private Queue<ScriptedTransaction> Next { get; } = new();
}
