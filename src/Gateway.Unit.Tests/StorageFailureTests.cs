using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

using Moq;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class StorageFailureTests
{
    [Theory]
    [InlineData("reserve dispatch")]
    [InlineData("decide approval")]
    [InlineData("update credentials")]
    [InlineData("save policy")]
    [InlineData("compare catalog")]
    [InlineData("lease notification")]
    [InlineData("withdraw proposal")]
    public void FailedConnectionReleasesTheWriterWithoutRetrying(string operation)
    {
        var gate = new Lock();
        var database = new Mock<IDatabase>(MockBehavior.Strict);
        var failure = new SqliteException("storage unavailable", 14);
        database.SetupGet(d => d.Writer).Returns(gate);
        database.Setup(d => d.Open()).Returns(() =>
        {
            Assert.True(gate.IsHeldByCurrentThread);
            throw failure;
        });
        var db = database.Object;
        var actor = new SystemOperator();
        var clock = new TestClock();
        var writer = new RegistryWriter(db, actor, clock);
        var scenario = new PolicyScenario();
        var draft = PolicyDraft.Create(scenario.State, [scenario.Revoke], []);
        var entry = new CallRecord(clock.Now, scenario.Agent, scenario.Tool.Id,
            true, "Pending", TimeSpan.Zero);
        var endpoint = new NotificationOptions { Endpoint = "https://receiver.example.test" };
        Action write = operation switch
        {
            "reserve dispatch" => () => new AuditTrail(db, clock, actor)
                .Reserve(entry, new(7, null, "global", null, "status")),
            "decide approval" => () => new ApprovalStore(db, clock, actor)
                .Decide(new(Guid.NewGuid()), true, new("Verified")),
            "update credentials" => () => new AccountStore(writer, db, clock, actor)
                .Find("sample-digest"),
            "save policy" => () => new Registry(writer, db, actor, clock).Publish(draft),
            "compare catalog" => () => new CatalogStore(writer, db, clock, actor,
                new EphemeralDataProtectionProvider()).ReserveComparison(),
            "lease notification" => () => new NotificationQueue(db, clock, Options.Create(endpoint)).Take(),
            "withdraw proposal" => () => new ProposalStore(db, actor, clock)
                .Respond(new(Guid.NewGuid()), 1, "withdraw"),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        Assert.Same(failure, Assert.Throws<SqliteException>(write));
        Assert.False(gate.IsHeldByCurrentThread);
        database.Verify(d => d.Open(), Times.Once);
    }

    [Fact]
    public void UnavailableApprovalHistoryCannotLookLikeAnEmptyQueue()
    {
        var database = new Mock<IDatabase>(MockBehavior.Strict);
        database.Setup(d => d.Open()).Throws(new SqliteException("storage unavailable", 14));
        var store = new ApprovalStore(database.Object, new TestClock(), new SystemOperator());
        Assert.Throws<SqliteException>(() => store.Waiting(true));
        Assert.Throws<SqliteException>(() => store.Alerts());
        database.VerifyGet(d => d.Writer, Times.Never);
    }
}
