using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class AccessReportTests
{
    [Fact]
    public async Task CountsOnlyMatchedVersionsAcrossOverlapsRestartAndRecreationAsync()
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        using var viewer = host.Client(host.Accounts.Issue(new(new("viewer"), "ReadOnly")));
        var agent = new AgentId("reports");
        var extra = new Assignment(agent, new("secondary"), new("CORE")) { Expires = clock.Now.AddHours(1) };
        host.Admin.Allow(extra.Role, new(new("jira"), new("read")), []);
        host.Admin.Assign(extra, true);
        await using (var client = await GatewayTests.ClientAsync(host.Endpoint, token))
        {
            Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
        }
        var report = await viewer.GetFromJsonAsync<AccessReportResponse>("/api/access-review?days=30");
        Assert.False(report!.Complete);
        Assert.Equal(4, report.Entries.Length);
        Assert.Equal(2, report.Entries.Count(row => row.Usage.LastUsed != null));
        Assert.All(report.Entries, row =>
        {
            Assert.True(row.Effective);
            Assert.Equal(row.Target.Contains("reporting") ? 1 : 0, row.Usage.Count);
        });
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/access-review?days=366")).StatusCode);
        await host.RestartAsync();
        var original = host.Admin.Read().Assignments.Single(a => a.Role.Value == "reporting");
        host.Admin.Assign(original, true);
        Assert.Equal(2, host.Audit.AccessReview(30).Entries.Count(row => row.Usage.Count == 1));
        host.Admin.Assign(original with { Expires = clock.Now.AddHours(2) }, true);
        Assert.Equal("Grant", Assert.Single(host.Audit.AccessReview(30).Entries, r => r.Usage.Count == 1).Kind);
        host.Admin.Allow(original.Role, new(new("jira"), new("read")), [], clock.Now.AddHours(2));
        host.Accounts.Remove(agent);
        host.Accounts.Create(agent);
        host.Admin.Assign(original, true);
        host.Accounts.Suspend(agent, true);
        Assert.All(host.Audit.AccessReview(30).Entries, r =>
        {
            Assert.False(r.Effective);
            Assert.Null(r.Usage.LastUsed);
        });
    }

    [Fact]
    public async Task LabelsLegacyCallsAndRetentionGapsSeparatelyAsync()
    {
        var clock = new TestClock { Now = DateTimeOffset.UtcNow.AddDays(2) };
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        Assert.True(host.Audit.AccessReview(1).Complete);
        var log = host.Resolve<IAuditTrail>();
        log.Append(new CallRecord(clock.Now.AddHours(-2), new("reports"), new(new("jira"), new("read")),
            true, "Succeeded", TimeSpan.FromSeconds(1)));
        var legacy = host.Audit.AccessReview(1);
        Assert.True(legacy.HasUnattributed);
        Assert.False(legacy.Complete);
        Assert.Equal(1, log.Purge(clock.Now.AddHours(-1)));
        var purged = host.Audit.AccessReview(1);
        Assert.False(purged.HasUnattributed);
        Assert.False(purged.Complete);
        clock.Now = clock.Now.AddDays(1);
        Assert.True(host.Audit.AccessReview(1).Complete);
    }

    [Fact]
    public async Task ReviewsOverlappingRolesAndBlocksTheLastRequiredReadAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        using var viewer = host.Client(host.Accounts.Issue(new(new("viewer"), "ReadOnly")));
        using var admin = host.Client(host.OperatorToken);
        var agent = new AgentId("reports");
        var read = new ToolId(new("jira"), new("read"));
        host.Admin.Allow(new("secondary"), read, []);
        host.Admin.Assign(new(agent, new("secondary"), new("CORE")), true);
        host.Admin.SaveSuite(new("scope", 0, true, [new(agent, read,
            [new(new("project"), "CORE", TypeCode.String)], "Allow")]));
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
        var report = host.Audit.AccessReview(7);
        var granted = report.Entries.Single(e => e.Target == "reporting/jira__read");
        var body = new { report.Revision, days = 7, versions = new[] { granted.Version.Value } };
        const string endpoint = "/api/access-review/drafts";
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync(endpoint, body)).StatusCode);
        var preview = await (await admin.PostAsJsonAsync(endpoint, body)).Content.ReadFromJsonAsync<PolicyPreviewResponse>();
        Assert.Contains("via secondary", Assert.Single(preview!.Review!.Alternatives));
        Assert.Equal(1, Assert.Single(preview.Review.Report.Entries).Usage.Count);
        Assert.True(Assert.Single(preview.Checks).Passed);
        var publish = "/api/drafts/" + preview.Id + "/publish";
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync(publish, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync(publish, null)).StatusCode);
        var saved = host.Audit.Changes()[0].Review!;
        Assert.Equal(preview.Id, saved.DraftId.Value);
        using (var connection = host.Resolve<IDatabase>().Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT review_evidence FROM changes ORDER BY id DESC LIMIT 1";
            var evidence = JsonSerializer.Deserialize<JsonElement>(
                Assert.IsType<string>(command.ExecuteScalar()));
            Assert.Equal(preview.Id.ToString("D"), evidence.GetProperty("DraftId").GetString());
            var entry = evidence.GetProperty("Report").GetProperty("Entries")[0];
            Assert.Equal(granted.Version.Value, entry.GetProperty("Version").GetString());
        }
        Assert.Equal(granted.Version, Assert.Single(saved.Report.Entries).Version);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(endpoint, body)).StatusCode);
        var updated = host.Audit.AccessReview(7);
        var remaining = updated.Entries.Single(e => e.Target == "reports/secondary/CORE");
        var remove = body with { Revision = updated.Revision, versions = [remaining.Version.Value] };
        var blocked = await (await admin.PostAsJsonAsync(endpoint, remove)).Content.ReadFromJsonAsync<PolicyPreviewResponse>();
        Assert.Empty(blocked!.Review!.Alternatives);
        Assert.False(Assert.Single(blocked.Checks).Passed);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync("/api/drafts/" + blocked.Id + "/publish", null)).StatusCode);
        Assert.Equal(updated.Revision, host.Admin.Read().Revision);
        Assert.Equal(2, jira.Invocations);
    }

    [Fact]
    public async Task LimitsDeadlinesAndRechecksPendingApprovalsAndPolicyAsync()
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var tool = new ToolId(new("jira"), new("read"));
        host.Admin.Review(tool, true);
        var member = host.Admin.Read().Assignments.Single() with { Expires = clock.Now.AddHours(2) };
        host.Admin.Assign(member, true);
        var report = host.Audit.AccessReview(1);
        var editor = host.Resolve<Selur.McpGateway.Abstractions.Application.IPolicyEditor>();
        var versions = report.Entries.Select(e => e.Version).ToImmutableArray();
        Assert.Throws<ConflictException>(() => editor.StageReview(report.Revision, 1, versions, clock.Now.AddHours(3)));
        var until = DateTimeOffset.FromUnixTimeMilliseconds(clock.Now.AddHours(1).ToUnixTimeMilliseconds());
        var first = editor.StageReview(report.Revision, 1, versions, until);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        Assert.Throws<ConflictException>(() => editor.Publish(first.Id));
        var second = editor.StageReview(report.Revision, 1, versions, until);
        Assert.Single(second.Approvals);
        host.Admin.Assign(member with { Expires = clock.Now.AddMinutes(90) }, true);
        Assert.Throws<ConflictException>(() => editor.Publish(second.Id));
        var fresh = host.Audit.AccessReview(1);
        var next = editor.StageReview(fresh.Revision, 1, [.. fresh.Entries.Select(e => e.Version)], until);
        editor.Publish(next.Id);
        Assert.All(host.Audit.AccessReview(1).Entries, r => Assert.Equal(until, r.Expires));
        clock.Now = until;
        Assert.Empty(host.Audit.AccessReview(1).Entries);
        Assert.Equal(0, jira.Invocations);
    }
}
