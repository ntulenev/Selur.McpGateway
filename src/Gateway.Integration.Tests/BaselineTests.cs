using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Integration.Tests;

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
        using var viewer = host.Client(host.Accounts.Issue(new(new("viewer"), "ReadOnly")));
        var role = new RoleId("reporting");
        var transition = new ToolId(new("jira"), new("transition"));
        void Permit(params string[] values)
        {
            host.Admin.Allow(role, transition, [new(new("status"), [.. values])]);
        }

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
        RoleComparison Report()
        {
            return editor.CompareRole("reports", 1);
        }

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

    [Fact]
    public async Task ReconcileOneGrantWhileTemporaryLocalAccessStaysIntactAsync()
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await using var wiki = new SyntheticService("wiki");
        await jira.StartAsync();
        await wiki.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        await host.RegisterAsync(jira);
        await host.Catalog.ConnectAsync(new(new("wiki"), new(wiki.Endpoint)), new(wiki.Key), default);
        var role = new RoleId("reporting");
        var transition = new ToolId(new("jira"), new("transition"));
        var read = new ToolId(new("wiki"), new("read"));
        host.Admin.Review(transition, true);
        host.Admin.Allow(role, transition, [new(new("status"), ["Done"])]);
        var editor = host.Resolve<IPolicyEditor>();
        editor.Pin("reports", role, host.Admin.Read().Revision, 0);
        host.Admin.Allow(role, transition, [new(new("status"), [])]);
        host.Admin.Allow(role, read, [], clock.Now.AddHours(3));
        RoleComparison Report()
        {
            return host.Resolve<IPolicyEditor>().CompareRole("reports", 1);
        }

        var drift = Report();
        Assert.Equal(2, drift.Differences.Length);
        var wikiKey = drift.Differences.Single(d => d.Kind == "Added").Observed.Edit.Key;
        var jiraKey = drift.Differences.Single(d => d.Kind == "Broadened").Observed.Edit.Key;
        var competing = editor.Correct("reports", 1, drift.Revision, [wikiKey]);
        Assert.Throws<ConflictException>(() => editor.Except("reports", 1, drift.Revision, wikiKey, "Migration", clock.Now.AddHours(4)));
        editor.Except("reports", 1, drift.Revision, wikiKey, "Migration", clock.Now.AddHours(1));
        Assert.Throws<ConflictException>(() => editor.Publish(competing.Id));
        Assert.Throws<ConflictException>(() => editor.Correct("reports", 1, drift.Revision, [wikiKey]));
        var version = host.Admin.Read().Grants.Single(g => g.Tool.Id == read).Version;
        var preview = editor.Correct("reports", 1, drift.Revision, [jiraKey]);
        editor.Publish(preview.Id);
        await host.RestartAsync();
        var result = Assert.Single(Report().Differences);
        Assert.Equal("Migration", result.Exception!.Reason);
        Assert.Equal(version, result.Observed.Version);
        string Status(string status)
        {
            return host.Admin.Read().Evaluate(new("reports"), "jira__transition",
            [new(new("project"), "CORE", TypeCode.String), new(new("status"), status, TypeCode.String)]).Result;
        }

        Assert.Equal("Deny", Status("Closed"));
        Assert.Equal("Require review", Status("Done"));
        Assert.Equal(0, jira.Invocations + wiki.Invocations);
        clock.Now = clock.Now.AddHours(1);
        Assert.Null(Assert.Single(Report().Differences).Exception);
        Assert.Equal(version, host.Admin.Read().Grants.Single(g => g.Tool.Id == read).Version);
        editor = host.Resolve<IPolicyEditor>();
        editor.Except("reports", 1, Report().Revision, wikiKey, "Incident", clock.Now.AddMinutes(30));
        host.Admin.Allow(role, read, [], clock.Now.AddHours(1));
        Assert.Null(Assert.Single(Report().Differences).Exception);
        host.Admin.Deny(role, transition);
        Assert.Throws<ConflictException>(() => editor.Correct("reports", 1, Report().Revision, [jiraKey]));
        clock.Now = clock.Now.AddHours(2);
        Assert.Contains(Report().Differences, d => d.Kind == "Expired");
        Assert.DoesNotContain(host.Admin.Read().Grants, g => g.Tool.Id == transition);
    }
}
