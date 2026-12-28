using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class SuspensionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepeatedSuspensionStatePreservesReviewsAndDraftsAsync(bool agent)
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        host.Admin.Review(new(new("jira"), new("read")), true);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        var approval = Assert.Single(host.Reviews.Waiting(false));
        var revision = host.Admin.Read().Revision;
        var history = host.Audit.Changes().ToArray();
        void Suspend(bool suspended, long? expected, bool missing = false)
        {
            if (agent)
                host.Accounts.Suspend(new(missing ? "missing" : "reports"), suspended, expected);
            else
                host.Catalog.Disable(new(missing ? "missing" : "jira"), suspended, expected);
        }

        Suspend(false, revision);
        Assert.Equal(revision, host.Admin.Read().Revision);
        Assert.Equal("Waiting", Assert.Single(host.Reviews.Approvals()).Status);
        Assert.Equal(approval.Id, Assert.Single(host.Reviews.Waiting(false)).Id);
        host.Reviews.Decide(approval.Id, true, new("Verified"));
        var editor = host.Resolve<IPolicyEditor>();
        var draft = editor.Stage(revision,
            [new(new(new("reports"), new("other"), new("OPS")), null, null, [], null, true)]);
        Suspend(false, null);
        Assert.Throws<ConflictException>(() => Suspend(false, revision - 1));
        Assert.Throws<ConflictException>(() => Suspend(false, revision, missing: true));
        Assert.Equal("Approved", Assert.Single(host.Reviews.Approvals()).Status);
        Assert.Equal(history, host.Audit.Changes().ToArray());
        editor.Publish(draft.Id);
        var published = host.Admin.Read().Revision;
        Suspend(true, published);
        Suspend(true, published + 1);
        Assert.Equal(published + 1, host.Admin.Read().Revision);
        Suspend(false, published + 1);
        Assert.Equal(published + 2, host.Admin.Read().Revision);
    }
}
