using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class LimitTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReservesOnlyOneConcurrentSlotAsync(bool byAgent)
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        if (byAgent)
        {
            host.Accounts.Budget(new("reports"), 1);
        }
        else
        {
            host.Catalog.Capacity(new("jira"), 1);
        }

        var log = host.Resolve<IAuditTrail>();
        var revision = host.Admin.Read().Revision;
        var agent = new AgentId("reports");
        var tool = new ToolId(new("jira"), new("read"));
        var calls = Enumerable.Range(0, 5).Select(_ => new CallRecord(DateTimeOffset.UtcNow, agent, tool,
            true, "Pending", TimeSpan.Zero)).ToArray();
        var replies = await Task.WhenAll(calls.Select(call => Task.Run(() =>
            log.Reserve(call, new(revision, null, "CORE", null, "")))));
        Assert.Single(replies, reply => reply == null);
        Assert.Equal(4, host.Audit.History().Count(c => c.Outcome == "Limited"));
        var before = jira.Requests;
        await using var connected = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Retry in", await GatewayTests.ReadAsync(connected, "jira"));
        Assert.Equal(before, jira.Requests);
        var pending = host.Audit.History().Single(c => c.Outcome == "Pending");
        log.Finish(pending.Correlation, "Succeeded", TimeSpan.Zero);
        if (byAgent)
        {
            host.Accounts.Budget(agent, 0);
        }
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(connected, "jira"));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    [InlineData(true, 20)]
    [InlineData(false, 3)]
    public async Task UnchangedLimitsPreserveApprovalDraftAndHistoryAsync(bool byAgent, int limit)
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        void SetLimit(int value, long? revision, bool missing = false)
        {
            if (byAgent)
                host.Accounts.Budget(new(missing ? "missing" : "reports"), value, revision);
            else
                host.Catalog.Capacity(new(missing ? "missing" : "jira"), value, revision);
        }

        SetLimit(limit, null);
        host.Admin.Review(new(new("jira"), new("read")), true);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        var approval = Assert.Single(host.Reviews.Waiting(false));
        var revision = host.Admin.Read().Revision;
        var history = host.Audit.Changes().ToArray();
        SetLimit(limit, revision);
        Assert.Equal(approval.Id, Assert.Single(host.Reviews.Waiting(false)).Id);
        host.Reviews.Decide(approval.Id, true, new("Verified"));
        var editor = host.Resolve<IPolicyEditor>();
        var draft = editor.Stage(revision,
            [new(new(new("reports"), new("other"), new("OPS")), null, null, [], null, true)]);

        SetLimit(limit, revision);
        SetLimit(limit, null);
        Assert.Throws<ConflictException>(() => SetLimit(limit, revision - 1));
        Assert.Throws<ConflictException>(() => SetLimit(limit, revision, missing: true));
        Assert.Equal(revision, host.Admin.Read().Revision);
        Assert.Equal(history, host.Audit.Changes().ToArray());
        Assert.Equal("Approved", Assert.Single(host.Reviews.Approvals()).Status);
        editor.Publish(draft.Id);
        var published = host.Admin.Read().Revision;
        SetLimit(limit + 1, published);
        Assert.Equal(published + 1, host.Admin.Read().Revision);
    }
}
