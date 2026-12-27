using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class ApprovalTests
{
    [Fact]
    public async Task ChangedArgumentsExpiryAndRediscoveryRequireNewApprovalAsync()
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        host.Admin.Allow(new("reporting"), new(new("jira"), new("transition")), [new(new("status"), [])]);
        host.Admin.Review(new(new("jira"), new("transition")), true);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        var before = jira.Requests;
        async Task AttemptAsync(string status)
        {
            var reply = await client.CallToolAsync("jira__transition",
                new Dictionary<string, object?> { ["project"] = "CORE", ["status"] = status });
            Assert.True(reply.IsError);
        }

        await AttemptAsync("private-write-marker");
        var first = host.Admin.Approvals().Single();
        Assert.Equal(1, host.Admin.Alerts().Pending);
        Assert.Equal(0, host.Admin.Alerts().Expiring);
        clock.Now = first.Expires.AddMinutes(-1);
        Assert.Equal(first.Id, Assert.Single(host.Admin.Waiting(true)).Id);
        Assert.Equal(1, host.Admin.Alerts().Expiring);
        host.Admin.Decide(Guid.Parse(first.Id), true, "Verified");
        await AttemptAsync("Different");
        Assert.Equal(2, host.Admin.Approvals().Length);
        clock.Now = first.Expires;
        Assert.DoesNotContain(host.Admin.Waiting(false), a => a.Id == first.Id);
        await AttemptAsync("private-write-marker");
        Assert.Equal(before, jira.Requests);
        host.AssertNotPersisted("private-write-marker");
        host.Admin.Decide(Guid.Parse(host.Admin.Approvals()[0].Id), true, "Verified");
        jira.Revision = "New definition";
        await host.Admin.RefreshAsync(new("jira"), null, default);
        before = jira.Requests;
        await AttemptAsync("private-write-marker");
        Assert.Equal(before, jira.Requests);
    }

    [Fact]
    public async Task ReviewsOneExactCallAndInvalidatesStaleApprovalsAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        using var reviewer = host.Client(host.Admin.Issue(new(new("reviewer"), "Reviewer")));
        using var reader = host.Client(host.Admin.Issue(new(new("reader"), "ReadOnly")));
        host.Admin.Review(new(new("jira"), new("read")), true);
        await using var first = await GatewayTests.ClientAsync(host.Endpoint, token);
        await using var second = await GatewayTests.ClientAsync(host.Endpoint, token);
        var before = jira.Requests;
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(first, "jira"));
        var item = Assert.Single(host.Admin.Approvals());
        Assert.Equal(before, jira.Requests);
        var url = "/api/approvals/" + item.Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(url)).StatusCode);
        Assert.True((await reviewer.GetAsync(url)).IsSuccessStatusCode);
        var decision = new { approve = true, reason = "Verified" };
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(url, decision)).StatusCode);
        Assert.True((await reviewer.PostAsJsonAsync(url, decision)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await reviewer.PostAsJsonAsync(url, decision)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await reviewer.GetAsync(url)).StatusCode);
        var replies = await Task.WhenAll(GatewayTests.ReadAsync(first, "jira"), GatewayTests.ReadAsync(second, "jira"));
        Assert.Single(replies, r => r == "jira CORE Open");
        Assert.Single(replies, r => r.Contains("Approval required"));
        var history = host.Admin.Timeline(item.Id);
        Assert.Equal("Awaiting review", history.Policy!.Reservation);
        var dispatch = host.Admin.Timeline(history.Dispatch!).Policy!;
        Assert.Equal(host.Admin.Read().Assignments.Single().Version, dispatch.AssignmentVersion);
        Assert.Equal(host.Admin.Read().Grants.Single().Version, dispatch.GrantVersion);
        Assert.Equal("reviewer", history.Reviewer);
        Assert.Equal("Consumed", history.Decision);
        Assert.Equal("Succeeded", history.DispatchOutcome);
        Assert.Equal(history.Reference, host.Admin.Timeline(history.Dispatch!).Reference);
        Assert.Contains("Verified", await reader.GetStringAsync("/api/audit/" + history.Dispatch));
        var next = host.Admin.Approvals().Single(a => a.Status == "Waiting");
        host.Admin.Decide(Guid.Parse(next.Id), false, "Outside scope");
        before = jira.Requests;
        Assert.Equal("Review rejected.", await GatewayTests.ReadAsync(first, "jira"));
        host.Admin.Review(new(new("jira"), new("read")), true);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(first, "jira"));
        host.Admin.Decide(Guid.Parse(host.Admin.Approvals()[0].Id), true, "Verified");
        host.Admin.Assign(new(new("reports"), new("reporting"), new("CORE")), false);
        Assert.Equal("Access denied.", await GatewayTests.ReadAsync(first, "jira"));
        Assert.Equal(before, jira.Requests);
    }
}
