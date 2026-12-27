using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class ApprovalTests
{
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
        var decision = new { approve = true, reason = "Verified" };
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(url, decision)).StatusCode);
        Assert.True((await reviewer.PostAsJsonAsync(url, decision)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await reviewer.PostAsJsonAsync(url, decision)).StatusCode);
        var replies = await Task.WhenAll(GatewayTests.ReadAsync(first, "jira"), GatewayTests.ReadAsync(second, "jira"));
        Assert.Single(replies, r => r == "jira CORE Open");
        Assert.Single(replies, r => r.Contains("Approval required"));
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
