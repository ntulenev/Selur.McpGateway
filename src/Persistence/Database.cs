using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Creates and opens the persistent gateway database.
/// </summary>
public sealed class Database : IDatabase
{
    /// <summary>
    /// Initializes a SQLite file and enforces referential integrity.
    /// </summary>
    /// <param name="options">
    /// The validated file location.
    /// </param>
    public Database(IOptions<StorageOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var path = Path.GetFullPath(options.Value.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true
        }.ToString();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = SCHEMA;
        command.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private readonly string _connectionString;
    private const string SCHEMA = """
        PRAGMA journal_mode = WAL;
        CREATE TABLE IF NOT EXISTS agents (id TEXT PRIMARY KEY, digest TEXT NOT NULL UNIQUE);
        CREATE TABLE IF NOT EXISTS assignments (
            agent TEXT REFERENCES agents(id) ON DELETE CASCADE, role TEXT, project TEXT,
            PRIMARY KEY (agent, role, project));
        CREATE TABLE IF NOT EXISTS services (id TEXT PRIMARY KEY, endpoint TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS secrets (
            source TEXT PRIMARY KEY REFERENCES services(id), protected_key TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS tools (
            source TEXT REFERENCES services(id), name TEXT, description TEXT, schema TEXT,
            parameters TEXT, required TEXT, PRIMARY KEY (source, name));
        CREATE TABLE IF NOT EXISTS grants (
            role TEXT, source TEXT, tool TEXT, rules TEXT, PRIMARY KEY (role, source, tool),
            FOREIGN KEY (source, tool) REFERENCES tools(source, name) ON DELETE CASCADE);
        CREATE TABLE IF NOT EXISTS calls (
            id INTEGER PRIMARY KEY, started TEXT, agent TEXT, source TEXT, tool TEXT,
            allowed INTEGER, outcome TEXT, duration INTEGER);
        """;
}
