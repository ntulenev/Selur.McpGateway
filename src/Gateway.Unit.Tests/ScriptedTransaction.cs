using System.Collections.Immutable;
using System.Data;
using System.Data.Common;
using System.Globalization;

using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class ScriptedTransaction : IStorageTransaction
{
    public ImmutableArray<T> Query<T>(string sql, Func<DbDataReader, T> read, params object?[] values)
    {
        Assert.False(Disposed || Committed);
        var (fragment, rows) = _reads.Dequeue();
        Assert.Contains(fragment, sql, StringComparison.OrdinalIgnoreCase);
        Queries.Add((sql, values));
        if (rows.Length == 0)
            return [];

        using var table = new DataTable { Locale = CultureInfo.InvariantCulture };
        var properties = rows[0].GetType().GetProperties();
        foreach (var column in properties)
            table.Columns.Add(column.Name, typeof(object));
        foreach (var row in rows)
            table.Rows.Add(properties.Select(p => p.GetValue(row) ?? DBNull.Value).ToArray());

        using var reader = table.CreateDataReader();
        var result = ImmutableArray.CreateBuilder<T>();
        while (reader.Read())
            result.Add(read(reader));
        return result.ToImmutable();
    }

    public int Execute(string sql, params object?[] values)
    {
        Assert.False(Disposed || Committed);
        Writes.Add((sql, values));
        return Affected(sql);
    }

    public void Commit()
    {
        Assert.False(Disposed || Committed);
        Assert.Empty(_reads);
        Committed = true;
    }

    public void Dispose() => Disposed = true;

    internal void Rows(string fragment, params object[] rows) => _reads.Enqueue((fragment, rows));

    internal void Revision(long value = 7) => Rows("MAX(id)", new { value });

    internal void Verify(bool committed = false)
    {
        Assert.True(Disposed);
        Assert.Equal(committed, Committed);
        Assert.Empty(_reads);
    }

    internal Func<string, int> Affected { get; set; } = _ => 1;
    internal bool Committed { get; private set; }
    internal bool Disposed { get; private set; }
    internal List<(string Sql, object?[] Values)> Queries { get; } = [];
    internal List<(string Sql, object?[] Values)> Writes { get; } = [];
    private readonly Queue<(string Fragment, object[] Rows)> _reads = [];
}
