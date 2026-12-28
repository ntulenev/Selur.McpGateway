using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Integration.Tests;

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
        var viewerToken = host.Accounts.Issue(new(new("reader"), "ReadOnly"));
        var membership = Assert.Single(host.Admin.Read().Assignments);
        for (var i = 0; i < 26; i++)
            host.Admin.Assign(membership with { Expires = TestClock.UtcMilliseconds().AddDays(i + 1) }, true);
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
        var rows = await admin.GetFromJsonAsync<PolicyRevisionResponse[]>(
            "/api/policy-history?tool=jira__read&version=" + grant.Version!.Value);
        var point = Assert.Single(Assert.Single(rows!).Changes).After;
        Assert.Equal(grant.Version!.Value, point.Version);
        AssertStoredIdentifiers(host, point);
        host.AssertNotPersisted(token);
    }

    private static void AssertStoredIdentifiers(GatewayHost host, PolicyPointResponse point)
    {
        using var connection = host.Resolve<IDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT delta FROM policy_history WHERE version=$version";
        command.Parameters.AddWithValue("$version", point.Version);
        var delta = JsonElement.Parse(Assert.IsType<string>(command.ExecuteScalar()));
        var stored = delta.GetProperty("After");
        Assert.Equal(point.Version, stored.GetProperty("Version").GetString());
        Assert.Equal(point.Registration, stored.GetProperty("Registration").GetString());
        Assert.Equal(point.Controls, stored.GetProperty("Controls").GetString());
    }

    [Fact]
    public async Task ReversesOnlyTheSelectedAssignmentAndRejectsRecreatedIdentitiesAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var editor = host.Resolve<IPolicyEditor>();
        var other = new Assignment(new("reports"), new("reporting"), new("OTHER"));
        var extra = new PolicyEdit(other, null, null, [], null, true);
        var draft = editor.Stage(host.Admin.Read().Revision, [extra, extra with { Assignment = other with { Project = new("APP") } }]);
        editor.Publish(draft.Id);
        var revision = host.Admin.Read().Revision;
        host.Admin.Assign(new(other.Agent, new("audit"), new("OPS")), true);
        await host.RestartAsync();
        editor = host.Resolve<IPolicyEditor>();
        var undo = editor.Revert(revision, [extra.Key]);
        Assert.Single(undo.Changes);
        editor.Publish(undo.Id);
        Assert.Equal(3, host.Admin.Read().Assignments.Length);
        Assert.DoesNotContain(host.Admin.Read().Assignments, a => a.Project == other.Project);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
        Assert.True((await client.CallToolAsync("jira__read", new Dictionary<string, object?> { ["project"] = "OTHER" })).IsError);
        Assert.Equal(1, jira.Invocations);
        var removed = host.Admin.Read().Revision;
        host.Admin.Assign(other, true);
        Assert.Throws<ConflictException>(() => editor.Revert(revision, [extra.Key]));
        host.Admin.Assign(other, false);
        Assert.Throws<ConflictException>(() => editor.Revert(removed, [extra.Key]));
        var beforeRecreation = host.Admin.Read().Revision;
        host.Accounts.Remove(other.Agent);
        host.Accounts.Create(other.Agent);
        Assert.Throws<ConflictException>(() => editor.Revert(beforeRecreation, [extra.Key]));
    }

    [Fact]
    public async Task HistoryReversesOnlyAnActualApprovalChangeAndKeepsOutputAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        var tool = new ToolId(new("jira"), new("read"));
        host.Admin.Review(tool, false, [new("result")]);
        await host.RestartAsync();
        var editor = host.Resolve<IPolicyEditor>();
        var item = editor.History(new(Tool: "jira__read"))[0];
        var change = Assert.Single(item.Changes);
        Assert.True(change.Before.TrustedText);
        Assert.False(change.After.TrustedText);
        Assert.Empty(change.Before.Projection!.Value);
        Assert.Equal("result", Assert.Single(change.After.Projection!.Value).Value);
        Assert.False(change.SupportsReversal());
        var legacy = change with
        {
            Before = change.Before with { Projection = null },
            After = change.After with { Projection = null }
        };
        Assert.False(legacy.SupportsReversal());
        Assert.Throws<ConflictException>(() =>
            editor.Revert(item.Revision, [change.After.Edit.Key]));

        host.Admin.Review(tool, true, [new("other")]);
        var mixed = editor.History(new(Tool: "jira__read"))[0];
        var control = Assert.Single(mixed.Changes);
        Assert.True(control.SupportsReversal());
        var preview = editor.Revert(mixed.Revision, [control.After.Edit.Key]);
        editor.Publish(preview.Id);
        var current = host.Admin.Read().Tools.Single(t => t.Id == tool);
        Assert.False(current.Review);
        Assert.Equal("other", Assert.Single(current.Projection).Value);
    }
}
