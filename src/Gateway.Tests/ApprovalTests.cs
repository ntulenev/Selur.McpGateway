using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Transport.Contracts;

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
        var first = host.Reviews.Approvals().Single();
        Assert.Equal(1, host.Reviews.Alerts().Pending);
        Assert.Equal(0, host.Reviews.Alerts().Expiring);
        clock.Now = first.Expires.AddMinutes(-1);
        Assert.Equal(first.Id, Assert.Single(host.Reviews.Waiting(true)).Id);
        Assert.Equal(1, host.Reviews.Alerts().Expiring);
        host.Reviews.Decide(first.Id, true, new("Verified"));
        await AttemptAsync("Different");
        Assert.Equal(2, host.Reviews.Approvals().Length);
        clock.Now = first.Expires;
        Assert.DoesNotContain(host.Reviews.Waiting(false), a => a.Id == first.Id);
        await AttemptAsync("private-write-marker");
        Assert.Equal(before, jira.Requests);
        host.AssertNotPersisted("private-write-marker");
        host.Reviews.Decide(host.Reviews.Approvals()[0].Id, true, new("Verified"));
        jira.Revision = "New definition";
        await host.Catalog.RefreshAsync(new("jira"), null, default);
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
        using var reviewer = host.Client(host.Accounts.Issue(new(new("reviewer"), "Reviewer")));
        using var reader = host.Client(host.Accounts.Issue(new(new("reader"), "ReadOnly")));
        host.Admin.Review(new(new("jira"), new("read")), true);
        await using var first = await GatewayTests.ClientAsync(host.Endpoint, token);
        await using var second = await GatewayTests.ClientAsync(host.Endpoint, token);
        var before = jira.Requests;
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(first, "jira"));
        var item = Assert.Single(host.Reviews.Approvals());
        Assert.Equal(before, jira.Requests);
        var reference = item.Id.Value.ToString("N");
        var url = "/api/approvals/" + reference;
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
        var history = host.Audit.Timeline(reference);
        Assert.Equal(item.Id, history.Reference);
        Assert.Equal("Awaiting review", history.Policy!.Reservation);
        var dispatch = host.Audit.Timeline(history.Dispatch!).Policy!;
        Assert.Equal(host.Admin.Read().Assignments.Single().Version, dispatch.AssignmentVersion);
        Assert.Equal(host.Admin.Read().Grants.Single().Version, dispatch.GrantVersion);
        Assert.Equal("reviewer", history.Reviewer);
        Assert.Equal("Consumed", history.Decision);
        Assert.Equal("Succeeded", history.DispatchOutcome);
        Assert.Equal(history.Reference, host.Audit.Timeline(history.Dispatch!).Reference);
        Assert.Contains("Verified", await reader.GetStringAsync("/api/audit/" + history.Dispatch));
        var next = host.Reviews.Approvals().Single(a => a.Status == "Waiting");
        host.Reviews.Decide(next.Id, false, new("Outside scope"));
        before = jira.Requests;
        Assert.Equal("Review rejected.", await GatewayTests.ReadAsync(first, "jira"));
        host.Admin.Review(new(new("jira"), new("read")), true);
        Assert.Equal("Review rejected.", await GatewayTests.ReadAsync(first, "jira"));
        host.Admin.Allow(new("reporting"), new(new("jira"), new("read")), [],
            TestClock.UtcMilliseconds().AddHours(1));
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(first, "jira"));
        host.Reviews.Decide(host.Reviews.Approvals()[0].Id, true, new("Verified"));
        host.Admin.Assign(new(new("reports"), new("reporting"), new("CORE")), false);
        Assert.Equal("Access denied.", await GatewayTests.ReadAsync(first, "jira"));
        Assert.Equal(before, jira.Requests);
    }

    [Fact]
    public async Task MissingDecisionsLeaveControlsAndPendingReviewsIntactAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        const string controls = "/api/review";
        var update = new { source = "jira", tool = "read", projection = new[] { "title" } };
        (await admin.PostAsJsonAsync(controls, new { update.source, update.tool, review = true }))
            .EnsureSuccessStatusCode();
        var revision = host.Admin.Read().Revision;
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        var approval = Assert.Single(host.Reviews.Waiting(false));
        var url = $"/api/approvals/{approval.Id.Value:N}";

        using var incomplete = await admin.PostAsJsonAsync(controls, update);
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);
        var state = host.Admin.Read();
        Assert.Equal(revision, state.Revision);
        var tool = state.Tools.Single(t => t.Id.Qualified == "jira__read");
        Assert.True(tool.Review);
        Assert.Empty(tool.Projection);
        using var missing = await admin.PostAsJsonAsync(url, new { reason = "Verified" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var invalid = await admin.PostAsJsonAsync(url, new { approve = true, reason = "Unlisted" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(approval.Id, Assert.Single(host.Reviews.Waiting(false)).Id);

        (await admin.PostAsJsonAsync(url, new { approve = false, reason = "Outside scope" }))
            .EnsureSuccessStatusCode();
        Assert.Equal("Rejected", Assert.Single(host.Reviews.Approvals()).Status);
        (await admin.PostAsJsonAsync(controls, new { update.source, update.tool, review = false }))
            .EnsureSuccessStatusCode();
        Assert.False(host.Admin.Read().Tools.Single(t => t.Id.Qualified == "jira__read").Review);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("verified")]
    [InlineData("Verified ")]
    [InlineData("Free text")]
    public void ApprovalReasonsRejectUnlistedLabels(string? value)
    {
        Assert.Throws<ArgumentException>(() => new ApprovalReason(value!));
    }

    [Theory]
    [InlineData(true, "Verified")]
    [InlineData(true, "Scheduled change")]
    [InlineData(false, "Outside scope")]
    [InlineData(false, "Insufficient evidence")]
    public async Task DecisionsPreserveReasonLabelsInHistoryAndHttpAsync(bool approve, string reason)
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        host.Admin.Review(new(new("jira"), new("read")), true);
        using var admin = host.Client(host.OperatorToken);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        var pending = Assert.Single(host.Reviews.Waiting(false));
        Assert.Null(pending.Reason);
        var reference = pending.Id.Value.ToString("N");
        (await admin.PostAsJsonAsync("/api/approvals/" + reference, new { approve, reason }))
            .EnsureSuccessStatusCode();
        var expected = new ApprovalReason(reason);
        Assert.Equal(expected, Assert.Single(host.Reviews.Approvals()).Reason);
        Assert.Equal(expected, host.Audit.Timeline(reference).Reason);
        var reviews = await admin.GetFromJsonAsync<ApprovalResponse[]>("/api/approvals");
        Assert.Equal(reason, Assert.Single(reviews!).Reason);
        var timeline = await admin.GetFromJsonAsync<TimelineResponse>("/api/audit/" + reference);
        Assert.Equal(reason, timeline!.Reason);
    }
}
