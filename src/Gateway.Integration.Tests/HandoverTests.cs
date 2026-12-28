using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Integration.Tests;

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
        host.Accounts.Budget(agent, 2);
        Assert.Throws<ArgumentException>(() => host.Accounts.StartHandover(agent, new(clock.Now.AddDays(2))));
        var until = clock.Now.AddHours(1);
        using var admin = host.Client(host.OperatorToken);
        var reply = await admin.PostAsJsonAsync("/api/agents/reports/handover", new { until });
        var next = (await reply.Content.ReadFromJsonAsync<TokenResponse>())!.Token;
        Assert.Throws<ConflictException>(() => host.Accounts.StartHandover(agent, new(until)));
        await using (var a = await GatewayTests.ClientAsync(host.Endpoint, original))
        await using (var b = await GatewayTests.ClientAsync(host.Endpoint, next))
        {
            var args = new Dictionary<string, object?> { ["project"] = "CORE", ["status"] = "Done" };
            Assert.True((await a.CallToolAsync("jira__transition", args)).IsError);
            host.Reviews.Decide(Assert.Single(host.Reviews.Waiting(false)).Id, true, new("Verified"));
            async Task<bool> SendAsync(ModelContextProtocol.Client.McpClient client)
            {
                return (await client.CallToolAsync("jira__transition", args)).IsError != true;
            }

            var results = await Task.WhenAll(SendAsync(a), SendAsync(b));
            Assert.Single(results, r => r);
            Assert.Equal(1, jira.Invocations);
            Assert.Single(host.Reviews.Waiting(false));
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
        var original = host.Accounts.Create(agent);
        using var first = host.Client(original);
        using var viewer = host.Client(host.Accounts.Issue(new(new("viewer"), "ReadOnly")));
        const string url = "/api/agents/worker/credentials";
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync(url)).StatusCode);
        var window = new HandoverWindow(clock.Now.AddHours(1));
        var oldId = host.Accounts.Credentials(agent).Current;
        var cancelled = host.Accounts.StartHandover(agent, window);
        var id = host.Accounts.Credentials(agent).Current;
        host.Accounts.CloseHandover(agent, id, true);
        Assert.Equal(oldId, host.Accounts.Credentials(agent).Current);
        using var invalid = host.Client(cancelled);
        Assert.Equal(HttpStatusCode.Unauthorized, (await invalid.GetAsync("/api/state")).StatusCode);
        var replacement = host.Accounts.StartHandover(agent, window);
        Assert.Throws<ConflictException>(() => host.Accounts.CloseHandover(agent, id, true));
        using var second = host.Client(replacement);
        Assert.Equal(HttpStatusCode.Forbidden, (await first.GetAsync("/api/state")).StatusCode);
        var oldUse = clock.Now.ToUnixTimeMilliseconds();
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal(HttpStatusCode.Forbidden, (await second.GetAsync("/api/state")).StatusCode);
        var pair = host.Accounts.Credentials(agent);
        using var admin = host.Client(host.OperatorToken);
        var activity = await admin.GetFromJsonAsync<CredentialActivityResponse>(url);
        Assert.Equal(pair.Current.Value.ToString("N"), activity!.Current);
        Assert.Equal(oldId.Value.ToString("N"), activity.Previous);
        Assert.Equal(oldUse, pair.PreviousUsed);
        Assert.Equal(clock.Now.ToUnixTimeMilliseconds(), pair.CurrentUsed);
        host.Accounts.Suspend(agent, true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/state")).StatusCode);
        host.Accounts.Suspend(agent, false);
        host.Accounts.CloseHandover(agent, pair.Current, false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await second.GetAsync("/api/state")).StatusCode);
        using var third = host.Client(host.Accounts.StartHandover(agent, window));
        host.Accounts.Rotate(agent);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await third.GetAsync("/api/state")).StatusCode);
        host.Accounts.StartHandover(agent, window);
        var active = host.Accounts.Credentials(agent).Current;
        clock.Now = window.Until;
        Assert.Throws<ConflictException>(() => host.Accounts.CloseHandover(agent, active, true));
        Assert.Null(host.Accounts.Credentials(agent).Previous);
        Assert.Contains(host.Audit.Changes(), c => c.Action == "Finish token handover");
        Assert.Contains(host.Audit.Changes(), c => c.Action == "Cancel token handover");
    }
}
