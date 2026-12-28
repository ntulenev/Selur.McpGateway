using Microsoft.Data.Sqlite;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class StorageUpgradeTests
{
    [Fact]
    public void FreshInstallationRunsEveryUpgradeBeforeRecoveringCalls()
    {
        using var tx = new ScriptedTransaction();
        tx.Rows("user_version", new { version = 0 });
        Database.Upgrade(tx, "destination");
        Assert.True(tx.Committed);
        var steps = tx.Writes.TakeWhile(w => !w.Sql.Contains("DELETE FROM notification_target")).ToArray();
        Assert.NotEmpty(steps);
        Assert.StartsWith("CREATE TABLE", steps[0].Sql);
        var versions = steps.Chunk(2).Select(pair => pair[1].Sql);
        Assert.Equal(Enumerable.Range(1, steps.Length / 2).Select(v => $"PRAGMA user_version = {v}"), versions);
        var target = tx.Writes[^2];
        Assert.Contains("INSERT INTO notification_target", target.Sql);
        Assert.Equal(new object?[] { "destination", (long)OperatorAlerts.Reminder.TotalMilliseconds }, target.Values);
        Assert.Contains("outcome='Pending'", tx.Writes[^1].Sql);

        using var reopen = new ScriptedTransaction();
        reopen.Rows("user_version", new { version = steps.Length / 2 });
        Database.Upgrade(reopen, null);
        Assert.True(reopen.Committed);
        Assert.Collection(reopen.Writes,
            clear => Assert.Contains("DELETE FROM notification_target", clear.Sql),
            recover => Assert.Contains("Outcome unknown", recover.Sql));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void IncompatibleVersionsDoNotChangeStorage(int version)
    {
        using var tx = new ScriptedTransaction();
        tx.Rows("user_version", new { version });
        Assert.Throws<InvalidOperationException>(() => Database.Upgrade(tx, null));
        Assert.False(tx.Committed);
        Assert.Empty(tx.Writes);
    }

    [Fact]
    public void FailedMigrationDoesNotAdvanceTheVersionOrCommitRecovery()
    {
        using var tx = new ScriptedTransaction { Affected = _ => throw new SqliteException("full", 13) };
        tx.Rows("user_version", new { version = 0 });
        Assert.Throws<SqliteException>(() => Database.Upgrade(tx, null));
        Assert.False(tx.Committed);
        Assert.StartsWith("CREATE TABLE", Assert.Single(tx.Writes).Sql);
    }

    [Theory]
    [InlineData(7, 3, 1, true)]
    [InlineData(7, 5, 1, false)]
    [InlineData(7, 3, 0, false)]
    [InlineData(8, 3, 1, false)]
    public void RegistrationLimitsAreJournaledOnlyAfterAnEffectiveUpdate(
        long revision, int current, int affected, bool committed)
    {
        var storage = new ScriptedDatabase();
        var writer = new RegistryWriter(storage, new SystemOperator(), new TestClock());
        var tx = storage.ExpectTransaction();
        tx.Revision();
        if (revision == 7)
        {
            tx.Rows("read budget", new { current });
            if (affected == 1)
                tx.Revision(committed ? 8 : 7);
        }
        tx.Affected = _ => affected;
        void Set()
        {
            writer.SetRegistrationValue("Budget", "bot", 5, "read budget", "write budget", revision);
        }

        if (revision != 7 || affected == 0)
            Assert.Throws<ConflictException>(Set);
        else
            Set();
        tx.Verify(committed);
        if (committed)
        {
            Assert.Equal(new object?[] { 5, "bot" }, tx.Writes[0].Values);
            Assert.Equal("Budget", tx.Writes[1].Values[2]);
        }
        else
        {
            Assert.DoesNotContain(tx.Writes, w => w.Sql.Contains("INSERT INTO changes"));
        }
    }
}
