using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Tests;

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
        using var viewer = host.Client(host.Admin.Issue(new(new("viewer"), "ReadOnly")));
        var agent = new AgentId("reports");
        var extra = new Assignment(agent, new("secondary"), new("CORE")) { Expires = clock.Now.AddHours(1) };
        host.Admin.Allow(extra.Role, new(new("jira"), new("read")), []);
        host.Admin.Assign(extra, true);
        await using (var client = await GatewayTests.ClientAsync(host.Endpoint, token))
        {
            Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
        }
        var report = await viewer.GetFromJsonAsync<AccessReport>("/api/access-review?days=30");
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
        Assert.Equal("Grant", Assert.Single(host.Admin.AccessReview(30).Entries, r => r.Usage.Count == 1).Kind);
        host.Admin.Allow(original.Role, new(new("jira"), new("read")), []);
        host.Admin.Remove(agent);
        host.Admin.Create(agent);
        host.Admin.Assign(original, true);
        host.Admin.Suspend(agent, true);
        Assert.All(host.Admin.AccessReview(30).Entries, r =>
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
        Assert.True(host.Admin.AccessReview(1).Complete);
        var log = host.Resolve<IAuditTrail>();
        log.Append(new CallRecord(clock.Now.AddHours(-2), new("reports"), new(new("jira"), new("read")),
            true, "Succeeded", TimeSpan.FromSeconds(1)));
        var legacy = host.Admin.AccessReview(1);
        Assert.True(legacy.HasUnattributed);
        Assert.False(legacy.Complete);
        Assert.Equal(1, log.Purge(clock.Now.AddHours(-1)));
        var purged = host.Admin.AccessReview(1);
        Assert.False(purged.HasUnattributed);
        Assert.False(purged.Complete);
        clock.Now = clock.Now.AddDays(1);
        Assert.True(host.Admin.AccessReview(1).Complete);
    }
}
