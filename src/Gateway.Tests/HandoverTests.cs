using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class HandoverTests
{
    [Fact]
    public async Task SharesApprovalAndBudgetAcrossTheOverlapAndExpiresAtDeadlineAsync()
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var original = await host.RegisterAsync(jira);
        var agent = new AgentId("reports");
        host.Admin.Allow(new("reporting"), new(new("jira"), new("transition")), [new(new("status"), ["Done"])]);
        host.Admin.Review(new(new("jira"), new("transition")), true);
        host.Admin.Budget(agent, 2);
        Assert.Throws<ArgumentException>(() => host.Admin.StartHandover(agent, new(clock.Now.AddDays(2))));
        var until = clock.Now.AddHours(1);
        using var admin = host.Client(host.OperatorToken);
        var reply = await admin.PostAsJsonAsync("/api/agents/reports/handover", new { until });
        var next = (await reply.Content.ReadFromJsonAsync<TokenResponse>())!.Token;
        Assert.Throws<ConflictException>(() => host.Admin.StartHandover(agent, new(until)));
        await using (var a = await GatewayTests.ClientAsync(host.Endpoint, original))
        await using (var b = await GatewayTests.ClientAsync(host.Endpoint, next))
        {
            var args = new Dictionary<string, object?> { ["project"] = "CORE", ["status"] = "Done" };
            Assert.True((await a.CallToolAsync("jira__transition", args)).IsError);
            host.Admin.Decide(Guid.Parse(Assert.Single(host.Admin.Waiting(false)).Id), true, "Verified");
            async Task<bool> SendAsync(ModelContextProtocol.Client.McpClient client) =>
                (await client.CallToolAsync("jira__transition", args)).IsError != true;
            var results = await Task.WhenAll(SendAsync(a), SendAsync(b));
            Assert.Single(results, r => r);
            Assert.Equal(1, jira.Invocations);
            Assert.Single(host.Admin.Waiting(false));
            Assert.Equal("jira CORE Done", await GatewayTests.ReadAsync(a, "jira"));
            Assert.Contains("budget", await GatewayTests.ReadAsync(b, "jira"));
        }
        await host.RestartAsync();
        using var old = host.Client(original);
        Assert.Equal(HttpStatusCode.Forbidden, (await old.GetAsync("/api/state")).StatusCode);
        clock.Now = until;
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.PostAsync("/mcp", null)).StatusCode);
        await using var current = await GatewayTests.ClientAsync(host.Endpoint, next);
        Assert.Equal("jira CORE Done", await GatewayTests.ReadAsync(current, "jira"));
        host.AssertNotPersisted(original);
        host.AssertNotPersisted(next);
    }
}
