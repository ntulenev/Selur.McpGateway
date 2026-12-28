using Microsoft.Data.Sqlite;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class AccountStorageTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void CredentialActivityStopsExposingPreviousUsageExactlyAtRetirement(long until, bool active)
    {
        var current = new CredentialId(Guid.NewGuid());
        var previous = new CredentialId(Guid.NewGuid());
        var tx = _storage.ExpectTransaction();
        tx.Rows("FROM agents", new
        {
            credential = current.Value.ToString("N"),
            last_used = -2L,
            previous_id = previous.Value.ToString("N"),
            previous_used = -3L,
            retire_at = until
        });
        var result = Accounts().Credentials(_agent);
        Assert.Equal(new CredentialActivity(current, -2, active ? previous : null, active ? -3 : null,
            active ? until : null), result);
        tx.Verify();
    }

    [Fact]
    public void HandoverRecordsTheNewIdentifierWithoutJournalingTheDigest()
    {
        var accounts = Accounts();
        var tx = _storage.ExpectTransaction();
        tx.Revision();
        tx.Revision(8);
        accounts.StartHandover(_agent, new(_clock.Now.AddMinutes(2)), "digest", 7);
        var values = tx.Writes[0].Values;
        var current = new CredentialId(Guid.ParseExact(Assert.IsType<string>(values[2]), "N"));
        Assert.Equal(120000L, values[1]);
        Assert.Equal("digest", values[3]);
        Assert.Contains(current.Value.ToString("N"), Assert.IsType<string>(tx.Writes[1].Values[3]));
        Assert.DoesNotContain("digest", tx.Writes[1].Values);
        tx.Verify(true);
        foreach (var cancel in new[] { true, false })
        {
            var end = _storage.ExpectTransaction();
            end.Revision(9);
            accounts.CloseHandover(_agent, current, cancel);
            Assert.Equal(new object?[] { "bot", current.Value.ToString("N"), 0L, cancel }, end.Writes[0].Values);
            Assert.Equal(cancel ? "Cancel token handover" : "Finish token handover", end.Writes[1].Values[2]);
            end.Verify(true);
        }
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("rotate")]
    [InlineData("handover")]
    [InlineData("cancel")]
    [InlineData("revoke")]
    public void StaleAccountsNeverCreateJournalEntries(string operation)
    {
        var accounts = Accounts();
        var tx = _storage.ExpectTransaction();
        tx.Affected = _ => 0;
        Action apply = operation switch
        {
            "remove" => () => accounts.Remove(_agent),
            "rotate" => () => accounts.Rotate(_agent, "digest"),
            "handover" => () => accounts.StartHandover(_agent, new(_clock.Now.AddMinutes(2)), "digest"),
            "cancel" => () => accounts.CloseHandover(_agent, new(Guid.NewGuid()), true),
            "revoke" => () => accounts.RevokeOperator(new("alice"), new(new string('1', 32))),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        Assert.Throws<ConflictException>(apply);
        Assert.Single(tx.Writes);
        tx.Verify();
    }

    [Fact]
    public void DuplicateRegistrationBecomesAConflictAndUnrelatedErrorsPropagate()
    {
        var accounts = Accounts();
        foreach (var code in new[] { 19, 13 })
        {
            var tx = _storage.ExpectTransaction();
            var failure = new SqliteException("storage", code);
            tx.Affected = _ => throw failure;
            if (code == 19)
                Assert.Throws<ConflictException>(() => accounts.Register(_agent, "digest"));
            else
                Assert.Same(failure, Assert.Throws<SqliteException>(() => accounts.Register(_agent, "digest")));
            tx.Verify();
            Assert.False(_storage.Writer.IsHeldByCurrentThread);
        }
        var matched = _storage.ExpectTransaction();
        matched.Rows("RETURNING id", new { id = "bot" });
        Assert.Equal(_agent, accounts.Find("digest"));
        Assert.Equal(new object?[] { "digest", 0L }, matched.Queries[0].Values);
        matched.Verify(true);
    }

    [Fact]
    public void OperatorLookupAndListingPreserveTheRegistrationForRevocation()
    {
        var row = new { id = "alice", permission = OperatorAccount.REVIEW, registration = new string('1', 32) };
        var accounts = Accounts();
        var create = _storage.ExpectTransaction();
        create.Revision(8);
        accounts.RegisterOperator(new(new(row.id), row.permission), "digest");
        Assert.Equal(new object?[] { row.id, "digest", row.permission }, create.Writes[0].Values);
        create.Verify(true);
        var find = _storage.ExpectTransaction();
        find.Rows("FROM operators", row);
        var found = accounts.FindOperator("digest");
        Assert.Equal(row.registration, found!.Registration);
        find.Verify();
        var list = _storage.ExpectTransaction();
        list.Rows("FROM operators", row);
        Assert.Equal(found, Assert.Single(accounts.Operators()));
        list.Verify();
        var revoke = _storage.ExpectTransaction();
        revoke.Revision(9);
        accounts.RevokeOperator(found.Id, new(row.registration));
        Assert.Equal(new object?[] { row.id, row.registration }, revoke.Writes[0].Values);
        revoke.Verify(true);
    }

    private AccountStore Accounts()
    {
        var actor = new SystemOperator();
        return new(new RegistryWriter(_storage, actor, _clock), _storage, _clock, actor);
    }

    private readonly AgentId _agent = new("bot");
    private readonly TestClock _clock = new();
    private readonly ScriptedDatabase _storage = new();
}
