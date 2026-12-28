using System.Security.Cryptography;

using Microsoft.AspNetCore.DataProtection;

using Moq;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class RegistrationStoreTests
{
    [Fact]
    public void CredentialChangesAuditIdentifiersWithoutCopyingCredentials()
    {
        var accounts = new AccountStore(_writer, _database.Object, _clock, _actor);
        var agent = new AgentId("reports");
        var account = new OperatorAccount(new("alice"), OperatorAccount.REVIEW);
        const string digest = "sample-digest";
        accounts.Register(agent, digest);
        accounts.Rotate(agent, digest, 1);
        accounts.RegisterOperator(account, digest);
        accounts.RevokeOperator(account.Id);
        accounts.Remove(agent, 3);
        Assert.Equal([
            ("Register agent", "reports"), ("Rotate token", "reports"),
            ("Create Reviewer", "alice"), ("Revoke operator", "alice"),
            ("Remove agent", "reports")
        ], _writer.Writes.ToArray());
        _database.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true, "Cancel token handover")]
    [InlineData(false, "Finish token handover")]
    public void HandoverKeepsTheCredentialReferenceAndDeadline(bool cancel, string action)
    {
        var accounts = new AccountStore(_writer, _database.Object, _clock, _actor);
        var agent = new AgentId("reports");
        var window = new HandoverWindow(_clock.Now.AddHours(1));
        Assert.Throws<ArgumentException>(() => accounts.StartHandover(agent, window, " "));
        Assert.Empty(_writer.Writes);
        accounts.StartHandover(agent, window, "digest");
        var start = Assert.Single(_writer.Writes);
        Assert.Equal("Start token handover", start.Action);
        Assert.EndsWith($" until {window.Until:O}", start.Target);
        var reference = start.Target.Split(' ')[0];
        Assert.StartsWith("reports/", reference);
        var id = Guid.ParseExact(reference.Split('/')[1], "N");
        accounts.CloseHandover(agent, new(id), cancel);
        Assert.Equal((action, reference), _writer.Writes.Last());
    }

    [Theory]
    [InlineData(true, "Suspend", 1)]
    [InlineData(false, "Resume", 0)]
    public void SuspensionAndLimitsUseSeparateRegistrationsAndObservedRevisions(
        bool disabled, string action, int value)
    {
        var accounts = new AccountStore(_writer, _database.Object, _clock, _actor);
        var catalog = CreateCatalog();
        accounts.Suspend(new("bot"), disabled, 7);
        catalog.Disable(new("jira"), disabled, 8);
        accounts.Budget(new("bot"), 15, 9);
        catalog.Capacity(new("jira"), 4, 10);
        Assert.Equal([
            (action + " agent", "bot", value, (long?)7),
            (action + " service", "jira", value, (long?)8),
            ("Agent budget", "bot", 15, (long?)9),
            ("Service capacity", "jira", 4, (long?)10)
        ], _writer.Settings.ToArray());
        _database.VerifyNoOtherCalls();
    }

    [Fact]
    public void DiscoveryChangesProtectKeysBeforeEnteringTheWriter()
    {
        var scenario = new PolicyScenario();
        var provider = new Mock<IDataProtectionProvider>(MockBehavior.Strict);
        var root = new Mock<IDataProtector>(MockBehavior.Strict);
        var service = new Mock<IDataProtector>(MockBehavior.Strict);
        provider.Setup(p => p.CreateProtector("Selur.ServiceKey.v1")).Returns(root.Object);
        root.Setup(p => p.CreateProtector("jira")).Returns(service.Object);
        var store = new CatalogStore(_writer, _database.Object, _clock, _actor, provider.Object);
        var key = new ServiceKey("synthetic");
        service.Setup(p => p.Protect(It.IsAny<byte[]>())).Throws(new CryptographicException());
        Assert.Throws<CryptographicException>(() =>
            store.Save(scenario.Service, key, scenario.State.Tools, false));
        Assert.Empty(_writer.Writes);
        service.Setup(p => p.Protect(It.IsAny<byte[]>())).Returns([1, 2]);
        store.Save(scenario.Service, key, scenario.State.Tools, false);
        store.Save(scenario.Service, key, scenario.State.Tools, true);
        store.Disconnect(scenario.Service.Id, 7);
        Assert.Equal([
            ("Connect service", "jira"), ("Refresh service", "jira"), ("Remove service", "jira")
        ], _writer.Writes.ToArray());
        _database.VerifyNoOtherCalls();
    }

    [Fact]
    public void InvalidIntervalsLimitsAndHistoryQueriesNeverOpenTheDatabase()
    {
        var source = new SourceId("jira");
        var catalog = CreateCatalog();
        var reports = new AccessReportReader(_clock, _database.Object);
        var audit = new AuditTrail(_database.Object, _clock, _actor);
        var writer = new RegistryWriter(_database.Object, _actor, _clock);
        foreach (var minutes in new[] { -1, 1, 4, 1441 })
            Assert.Throws<ArgumentException>(() => catalog.Schedule(source, minutes));
        foreach (var days in new[] { 0, 366 })
            Assert.Throws<ArgumentOutOfRangeException>(() => reports.AccessReview(days));
        Assert.Throws<ArgumentException>(() => audit.Search(null, new string('x', 129)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            writer.SetRegistrationValue("limit", "bot", -1, "", ""));
        _database.VerifyNoOtherCalls();
    }

    private CatalogStore CreateCatalog() =>
        new(_writer, _database.Object, _clock, _actor, new EphemeralDataProtectionProvider());

    private readonly Mock<IDatabase> _database = new(MockBehavior.Strict);
    private readonly RecordingWriter _writer = new();
    private readonly TestClock _clock = new();
    private readonly SystemOperator _actor = new();
}
