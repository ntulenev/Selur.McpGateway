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
            async Task<bool> SendAsync(ModelContextProtocol.Client.McpClient client)
            {
                return (await client.CallToolAsync("jira__transition", args)).IsError != true;
            }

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

    [Fact]
    public async Task TracksUseAndRetiresOnlyTheSelectedCredentialAsync()
    {
        var clock = new TestClock();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var agent = new AgentId("worker");
        var admin = host.Admin;
        var original = admin.Create(agent);
        using var first = host.Client(original);
        using var viewer = host.Client(admin.Issue(new(new("viewer"), "ReadOnly")));
        const string url = "/api/agents/worker/credentials";
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync(url)).StatusCode);
        var window = new HandoverWindow(clock.Now.AddHours(1));
        var oldId = admin.Credentials(agent).Current;
        var cancelled = admin.StartHandover(agent, window);
        var id = Guid.Parse(admin.Credentials(agent).Current);
        admin.CloseHandover(agent, id, true);
        Assert.Equal(oldId, admin.Credentials(agent).Current);
        using var invalid = host.Client(cancelled);
        Assert.Equal(HttpStatusCode.Unauthorized, (await invalid.GetAsync("/api/state")).StatusCode);
        var replacement = admin.StartHandover(agent, window);
        Assert.Throws<ConflictException>(() => admin.CloseHandover(agent, id, true));
        using var second = host.Client(replacement);
        Assert.Equal(HttpStatusCode.Forbidden, (await first.GetAsync("/api/state")).StatusCode);
        var oldUse = clock.Now.ToUnixTimeMilliseconds();
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal(HttpStatusCode.Forbidden, (await second.GetAsync("/api/state")).StatusCode);
        var pair = admin.Credentials(agent);
        Assert.Equal(oldUse, pair.PreviousUsed);
        Assert.Equal(clock.Now.ToUnixTimeMilliseconds(), pair.CurrentUsed);
        admin.Suspend(agent, true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/state")).StatusCode);
        admin.Suspend(agent, false);
        admin.CloseHandover(agent, Guid.Parse(pair.Current), false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await second.GetAsync("/api/state")).StatusCode);
        using var third = host.Client(admin.StartHandover(agent, window));
        admin.Rotate(agent);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await third.GetAsync("/api/state")).StatusCode);
        admin.StartHandover(agent, window);
        var active = Guid.Parse(admin.Credentials(agent).Current);
        clock.Now = window.Until;
        Assert.Throws<ConflictException>(() => admin.CloseHandover(agent, active, true));
        Assert.Null(admin.Credentials(agent).Previous);
        Assert.Contains(admin.Changes(), c => c.Action == "Finish token handover");
        Assert.Contains(admin.Changes(), c => c.Action == "Cancel token handover");
    }
}
