using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class AuditTests
{
    [Fact]
    public async Task RecordsUncertainRemoteWriteWithoutRepeatingItAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        host.Admin.Allow(new("reporting"), new(new("jira"), new("transition")), [new(new("status"), ["Done"])]);
        using (var connection = host.Resolve<IDatabase>().Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                CREATE TRIGGER interrupt BEFORE UPDATE ON calls WHEN NEW.outcome='Succeeded'
                BEGIN SELECT RAISE(ABORT,'disk error'); END
                """;
            command.ExecuteNonQuery();
            await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
            var result = await client.CallToolAsync("jira__transition",
                new Dictionary<string, object?> { ["project"] = "CORE", ["status"] = "Done" });
            Assert.True(result.IsError);
        }
        Assert.Equal("Done", jira.Status);
        Assert.Equal("Pending", Assert.Single(host.Admin.History()).Outcome);
        var count = jira.Requests;
        await host.RestartAsync();
        Assert.Equal("Outcome unknown", Assert.Single(host.Admin.History()).Outcome);
        Assert.Equal(count, jira.Requests);
    }

    [Fact]
    public async Task RecoversInterruptedDispatchAndStopsIfIntentCannotBeRecordedAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var before = jira.Requests;
        var pending = new CallRecord(DateTimeOffset.UtcNow, new("reports"), new(new("jira"), new("read")),
            true, "Pending", TimeSpan.Zero);
        host.Resolve<IAuditTrail>().Append(pending);
        await host.RestartAsync();
        var recovered = Assert.Single(host.Admin.History());
        Assert.Equal("Outcome unknown", recovered.Outcome);
        Assert.Equal(pending.Correlation, recovered.Correlation);
        using var connection = host.Resolve<IDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TRIGGER stop BEFORE INSERT ON calls BEGIN SELECT RAISE(ABORT,'disk error'); END";
        command.ExecuteNonQuery();
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        var result = await client.CallToolAsync("jira__read", new Dictionary<string, object?> { ["project"] = "CORE" });
        Assert.True(result.IsError);
        Assert.Equal(before, jira.Requests);
    }
}
