using System.Net;
using System.Net.Http.Json;

using Microsoft.Extensions.Options;

using Selur.McpGateway.Hosting;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class CredentialTests
{
    [Fact]
    public async Task DetectsPersistedValuesBeforeAndAfterCheckpointAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        const string marker = "persisted-test-agent";
        host.Accounts.Create(new(marker));
        Assert.Throws<Xunit.Sdk.EqualException>(() => host.AssertNotPersisted(marker));

        using var connection = host.Resolve<Persistence.IDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
        command.ExecuteNonQuery();
        Assert.Throws<Xunit.Sdk.EqualException>(() => host.AssertNotPersisted(marker));
    }

    [Fact]
    public async Task RotatesInPlaceWithNoCredentialsInResponsesAuditLogsOrDatabaseAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var original = jira.Key;
        var token = await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        await using var agent = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(agent, "jira"));

        var invalid = Guid.NewGuid().ToString("N");
        using var rejected = await admin.PostAsJsonAsync("/api/refresh", new { source = "jira", key = invalid });
        Assert.Equal(HttpStatusCode.BadGateway, rejected.StatusCode);
        var rejectedBody = await rejected.Content.ReadAsStringAsync();
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(agent, "jira"));

        jira.Key = Guid.NewGuid().ToString("N");
        using var accepted = await admin.PostAsJsonAsync("/api/refresh", new { source = "jira", key = jira.Key });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(agent, "jira"));
        jira.EchoSecret = true;
        Assert.Equal("Service response withheld.", await GatewayTests.ReadAsync(agent, "jira"));
        jira.Fail = true;
        Assert.Equal("Tool execution failed.", await GatewayTests.ReadAsync(agent, "jira"));
        var marker = Guid.NewGuid().ToString("N");
        var denied = await agent.CallToolAsync("jira__read",
            new Dictionary<string, object?> { ["project"] = "CORE", ["private"] = marker });
        Assert.True(denied.IsError);
        var state = await admin.GetStringAsync("/api/state");
        var audit = await admin.GetStringAsync("/api/audit");
        Assert.Equal(6, host.Audit.History().Length);
        Assert.NotEmpty(host.Logs.Entries);
        foreach (var value in new[] { original, invalid, jira.Key, token, host.OperatorToken, marker })
        {
            Assert.DoesNotContain(value, state + audit + host.Logs.Entries + rejectedBody);
            host.AssertNotPersisted(value);
        }

        jira.EchoSecret = jira.Fail = false;
        await host.RestartAsync();
        Assert.Equal(6, host.Audit.History().Length);
        await using var reconnected = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(reconnected, "jira"));
    }

    [Fact]
    public async Task AuthenticatesEveryRequestAndSeparatesOperatorPrivilegeAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = host.Accounts.Create(new("agent"));
        using var agent = host.Client(token);
        using var admin = host.Client(host.OperatorToken);
        Assert.Contains("Operator sign in", await admin.GetStringAsync("/"));
        Assert.Contains("/version", await admin.GetStringAsync("/console.js"));
        using var denied = await agent.GetAsync("/api/state");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var forbidden = await admin.PostAsync("/mcp", null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var conflict = await admin.PostAsJsonAsync("/api/agents", new { agent = "agent" });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var invalid = await admin.PostAsJsonAsync("/api/agents", new { agent = "name with spaces" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        host.Accounts.Remove(new("agent"));
        using var removed = await agent.PostAsync("/mcp", null);
        Assert.Equal(HttpStatusCode.Unauthorized, removed.StatusCode);
        admin.DefaultRequestHeaders.Add("Origin", "https://other.invalid");
        using var crossOrigin = await admin.GetAsync("/api/state");
        Assert.Equal(HttpStatusCode.Forbidden, crossOrigin.StatusCode);
    }

    [Fact]
    public async Task TimeoutAndOfflineServerReturnSafeAuditedFailuresAsync()
    {
        await using var host = new GatewayHost { Deadline = TimeSpan.FromSeconds(2) };
        await host.StartAsync();
        string token;
        await using (var jira = new SyntheticService("jira"))
        {
            await jira.StartAsync();
            token = await host.RegisterAsync(jira);
            jira.Delay = TimeSpan.FromSeconds(8);
            await using var slow = await GatewayTests.ClientAsync(host.Endpoint, token);
            Assert.Equal("Service unavailable.", await GatewayTests.ReadAsync(slow, "jira"));
        }

        await using var offline = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("Service unavailable.", await GatewayTests.ReadAsync(offline, "jira"));
        Assert.Equal(2, host.Audit.History().Length);
        Assert.All(host.Audit.History(), entry =>
        {
            Assert.Equal("Failed", entry.Outcome);
            Assert.True(entry.Allowed);
        });
    }

    [Fact]
    public async Task SimulatesAccessWithoutContactingServicesAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        var clock = new TestClock();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        using var op = host.Client(host.OperatorToken);
        var before = jira.Requests;
        var body = new { agent = "reports", tool = "jira__read", arguments = new { project = "CORE" } };
        Assert.Contains("\"allowed\":true", await (await op.PostAsJsonAsync("/api/preview", body)).Content.ReadAsStringAsync());
        var assignment = Assert.Single(host.Admin.Read().Assignments);
        host.Admin.Assign(assignment with { Expires = clock.Now.AddMinutes(1) }, true);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Contains("\"allowed\":false", await (await op.PostAsJsonAsync("/api/preview", body)).Content.ReadAsStringAsync());
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("Access denied.", await GatewayTests.ReadAsync(client, "jira"));
        Assert.Equal(before, jira.Requests);
    }

    [Theory]
    [InlineData("Reviewer")]
    [InlineData("ReadOnly")]
    public async Task NamedOperatorsAreLimitedAndIndividuallyRevocableAsync(string role)
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = host.Accounts.Issue(new(new("auditor"), role));
        using var user = host.Client(token);
        using var manager = host.Client(host.Accounts.Issue(new(new("lead"), "Administrator")));
        Assert.True((await user.GetAsync("/api/state")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync("/api/agents", new { agent = "a" })).StatusCode);
        Assert.True((await manager.DeleteAsync("/api/operators/auditor")).IsSuccessStatusCode);
        Assert.Equal("lead", host.Audit.Changes()[0].Actor);
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.GetAsync("/api/state")).StatusCode);
        host.AssertNotPersisted(token);
    }

    [Fact]
    public async Task RejectsMissingOperatorCredentialOnStartupAsync()
    {
        await using var app = Composition.Build(["--Operator:Token=", "--Logging:LogLevel:Default=None"]);
        await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync());
    }
}
