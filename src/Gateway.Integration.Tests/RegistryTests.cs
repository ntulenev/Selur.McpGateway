using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class RegistryTests : ICurrentOperator
{
    public string Name => "fixture";

    [Fact]
    public async Task RawWriterRollsBackTheMutationAndJournalTogetherAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        var db = host.Resolve<IDatabase>();
        var writer = new RegistryWriter(db, this, TimeProvider.System);
        var registry = new Registry(writer, db, this, TimeProvider.System);
        var before = registry.Read().Revision;
        long Register(bool interrupt)
        {
            return writer.Write("Register agent", "bot", tx =>
        {
            using var command = tx.Connection!.CreateCommand();
            command.Transaction = tx;
            command.CommandText = "INSERT INTO agents(id,digest) VALUES ('bot','sample')";
            Assert.Equal(1, command.ExecuteNonQuery());
            if (interrupt)
                throw new InvalidOperationException("Interrupted before commit.");
        });
        }

        Assert.Throws<InvalidOperationException>(() => Register(true));
        Assert.Equal(before, registry.Read().Revision);
        Assert.Empty(registry.Read().Agents);
        var revision = Register(false);
        Assert.True(revision > before);
        Assert.Equal(revision, registry.Read().Revision);
        Assert.Equal("bot", Assert.Single(registry.Read().Agents).Value);
    }

    [Fact]
    public void PersistsRotationsAndRevokesDriftedSchemas()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.db");
        var options = Options.Create(new StorageOptions { Path = path });
        var protection = new EphemeralDataProtectionProvider();
        try
        {
            var database = new Database(options, Options.Create(new NotificationOptions()));
            var writer = new RegistryWriter(database, this, TimeProvider.System);
            var store = new Registry(writer, database, this, TimeProvider.System);
            var accounts = new AccountStore(writer, database, TimeProvider.System, this);
            var catalog = new CatalogStore(writer, database, TimeProvider.System, this, protection);
            var service = new Service(new("jira"), new(new Uri("http://localhost/mcp")));
            var tool = new ToolDefinition(new(service.Id, new("read")), "Read", "{}", [], []);
            var role = new RoleId("reader");
            var assignment = new Assignment(new("reporter"), role, new("global"));
            accounts.Register(assignment.Agent, "verifier");
            store.Assign(assignment, true);
            catalog.Save(service, new("initial"), [tool], false);
            Assert.Empty(store.Read().Effective(assignment.Agent));
            var grant = new Grant(role, tool, []);
            store.Permit(grant);
            catalog.Save(service, new("rotated"), [tool], true);
            var clock = new TestClock();
            var expires = clock.Now.AddHours(1);
            store.Assign(assignment with { Expires = expires }, true);
            var restored = new Database(options, Options.Create(new NotificationOptions()));
            var nextWriter = new RegistryWriter(restored, this, clock);
            var reopened = new Registry(nextWriter, restored, this, clock);
            var refreshed = new CatalogStore(nextWriter, restored, clock, this, protection);
            Assert.Single(reopened.Read().Effective(assignment.Agent));
            clock.Now = expires;
            Assert.Empty(reopened.Read().Effective(assignment.Agent));
            store.Assign(assignment, true);
            store.Permit(new Grant(role, tool, []) { Expires = expires });
            Assert.Empty(reopened.Read().Effective(assignment.Agent));
            clock.Now = expires.AddSeconds(-1);
            Assert.Single(reopened.Read().Effective(assignment.Agent));
            clock.Now = expires.AddSeconds(1);
            Assert.Empty(reopened.Read().Effective(assignment.Agent));
            store.Permit(grant);
            Assert.Single(reopened.Read().Effective(assignment.Agent));
            Assert.Equal("rotated", refreshed.Get(service).Value);
            var prior = Assert.Single(reopened.Read().Services);
            var moved = prior with { Endpoint = new(new Uri("http://localhost/changed")) };
            Assert.Throws<ServiceException>(() => refreshed.Get(moved));
            store.Assign(assignment with { Expires = expires.AddHours(1) }, true);
            Assert.Throws<ConflictException>(() => refreshed.Save(prior, new("stale"), [tool], true));
            Assert.Equal("rotated", refreshed.Get(service).Value);
            refreshed.Save(service, new("rotated"), [tool with { Schema = "changed" }], true);
            Assert.Empty(store.Read().Grants);
            Assert.Throws<ConflictException>(() => store.Permit(grant));
            Assert.Equal(assignment.Agent, accounts.Find("verifier"));
            accounts.Remove(assignment.Agent);
            Assert.Null(accounts.Find("verifier"));
            Assert.Empty(store.Read().Assignments);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
