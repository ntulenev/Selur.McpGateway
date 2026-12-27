using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class PolicyJournalTests
{
    [Fact]
    public async Task HistoryFollowsVersionAcrossRestartAndPaginatesAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var viewerToken = host.Admin.Issue(new(new("reader"), "ReadOnly"));
        var membership = Assert.Single(host.Admin.Read().Assignments);
        for (var i = 0; i < 26; i++)
            host.Admin.Assign(membership with { Expires = DateTimeOffset.UtcNow.AddDays(i + 1) }, true);
        await host.RestartAsync();
        var editor = host.Resolve<IPolicyEditor>();
        var page = editor.History(new(Agent: "reports", Role: "reporting"));
        Assert.Equal(25, page.Length);
        Assert.Equal(2, editor.History(new(page[^1].Revision, Agent: "reports")).Length);
        var change = Assert.Single(page[0].Changes);
        Assert.NotEqual(change.Before.Version, change.After.Version);
        Assert.NotEqual(change.Before.Edit.Assignment!.Expires, change.After.Edit.Assignment!.Expires);
        using var viewer = host.Client(viewerToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/policy-history")).StatusCode);
        using var admin = host.Client(host.OperatorToken);
        var grant = Assert.Single(host.Admin.Read().Grants);
        var rows = await admin.GetFromJsonAsync<PolicyRevision[]>("/api/policy-history?tool=jira__read&version=" + grant.Version);
        Assert.Equal(grant.Version, Assert.Single(Assert.Single(rows!).Changes).After.Version);
        host.AssertNotPersisted(token);
    }
}
