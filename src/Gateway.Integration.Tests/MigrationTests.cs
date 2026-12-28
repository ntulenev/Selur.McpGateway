using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class MigrationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(999)]
    public void UpgradesOnceAndRejectsFutureSchemas(int version)
    {
        WithDatabase((connection, options) =>
        {
            Execute(connection, $"""
                CREATE TABLE agents(id TEXT PRIMARY KEY, digest TEXT NOT NULL UNIQUE);
                INSERT INTO agents VALUES ('demo','test-hash');
                PRAGMA user_version={version};
                """);
            if (version > 0)
            {
                Assert.Throws<InvalidOperationException>(() => new Database(options, Options.Create(new NotificationOptions())));
                Assert.Equal(0L, Execute(connection, "SELECT count(*) FROM sqlite_master WHERE name='services'"));
                Assert.Equal((long)version, Execute(connection, "PRAGMA user_version"));
                return;
            }
            _ = new Database(options, Options.Create(new NotificationOptions()));
            _ = new Database(options, Options.Create(new NotificationOptions()));
            Assert.Equal("test-hash", Execute(connection, "SELECT digest FROM agents"));
            Assert.True((long)Execute(connection, "PRAGMA user_version")! > 0);
        });
    }

    [Fact]
    public void RollsBackAnInterruptedMigration()
    {
        WithDatabase((connection, options) =>
        {
            Execute(connection, "CREATE TABLE seed(id); CREATE INDEX calls ON seed(id)");
            Assert.Throws<SqliteException>(() => new Database(options, Options.Create(new NotificationOptions())));
            Assert.Equal(0L, Execute(connection, "PRAGMA user_version"));
            Assert.Equal(0L, Execute(connection, "SELECT count(*) FROM sqlite_master WHERE name='agents'"));
            Execute(connection, "DROP INDEX calls");
            _ = new Database(options, Options.Create(new NotificationOptions()));
        });
    }

    private static object? Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void WithDatabase(Action<SqliteConnection, IOptions<StorageOptions>> run)
    {
        var path = Path.GetTempFileName();
        try
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=false");
            connection.Open();
            run(connection, Options.Create(new StorageOptions { Path = path }));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
