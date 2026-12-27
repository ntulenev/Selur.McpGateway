using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class BaselineTests
{
    [Fact]
    public async Task PinsPublishedRoleAcrossRestartAndComparesScopeAndControlsAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        using var viewer = host.Client(host.Admin.Issue(new(new("viewer"), "ReadOnly")));
        var role = new RoleId("reporting");
        var transition = new ToolId(new("jira"), new("transition"));
        void Permit(params string[] values) => host.Admin.Allow(role, transition, [new(new("status"), [.. values])]);
        Permit("Done", "Closed");
        var before = host.Admin.Read().Revision;
        const string url = "/api/baselines";
        var data = new { name = "reports", role = role.Value, revision = before, replace = 0 };
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync(url, data)).StatusCode);
        (await admin.PostAsJsonAsync(url, data)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(url, data)).StatusCode);
        Assert.Equal(before, host.Admin.Read().Revision);
        await host.RestartAsync();
        var editor = host.Resolve<IPolicyEditor>();
        RoleComparison Report() => editor.CompareRole("reports", 1);
        Assert.Empty(Report().Differences);
        var count = jira.Requests;
        Permit("Done");
        var narrow = Assert.Single(Report().Differences);
        Assert.Equal("Narrowed", narrow.Kind);
        Assert.NotNull(narrow.Actor);
        Permit("Open");
        Assert.Equal("Mixed", Assert.Single(Report().Differences).Kind);
        Permit();
        Assert.Equal("Broadened", Assert.Single(Report().Differences).Kind);
        host.Admin.Deny(role, transition);
        Assert.Equal("Removed", Assert.Single(Report().Differences).Kind);
        Permit("Done", "Closed");
        host.Admin.Review(transition, true);
        Assert.Equal("Incompatible", Assert.Single(Report().Differences).Kind);
        var revision = host.Admin.Read().Revision;
        Assert.Throws<ConflictException>(() => editor.Pin("reports", role, before, 1));
        Assert.Equal(2, editor.Pin("reports", role, revision, 1).Version);
        Assert.False(Report().Current);
        Assert.Empty(editor.CompareRole("reports", 2).Differences);
        Assert.Equal(2, editor.Baselines().Length);
        Assert.Equal(count, jira.Requests);
        Assert.Equal(revision, host.Admin.Read().Revision);
    }
}
