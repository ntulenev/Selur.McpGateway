using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class DirectWriteTests
{
    [Fact]
    public async Task OldEditorsCannotRecreateOrReplaceChangedAccessAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var op = host.Client(host.OperatorToken);
        var revision = host.Admin.Read().Revision;
        var condition = new { revision, create = false };
        var grant = new { role = "reporting", source = "jira", tool = "read", rules = Array.Empty<object>(), condition };
        var membership = new { role = "reporting", agent = "reports", project = "CORE", condition };
        var controls = new { source = "jira", tool = "read", review = false, condition };
        var duplicate = grant with { condition = condition with { create = true } };
        Assert.Equal(HttpStatusCode.Conflict, (await op.PostAsJsonAsync("/api/grant", duplicate)).StatusCode);
        Assert.Equal(revision, host.Admin.Read().Revision);
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync("/api/deny", grant)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await op.PostAsJsonAsync("/api/grant", grant)).StatusCode);
        Assert.Empty(host.Admin.Read().Grants);
        var fresh = condition with { revision = host.Admin.Read().Revision };
        Assert.Equal(HttpStatusCode.Conflict,
            (await op.PostAsJsonAsync("/api/grant", grant with { condition = fresh })).StatusCode);
        var recreate = grant with { condition = fresh with { create = true } };
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync("/api/grant", recreate)).StatusCode);
        var snapshot = host.Admin.Read();
        foreach (var (path, body) in new (string, object)[]
        {
            ("grant", grant), ("deny", grant), ("assign", membership),
            ("revoke", membership), ("review", controls)
        })
        {
            var response = await op.PostAsJsonAsync("/api/" + path, body);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }
        Assert.Equal(snapshot.Revision, host.Admin.Read().Revision);
        Assert.Equal(snapshot.Grants.Single().Version, host.Admin.Read().Grants.Single().Version);
    }

    [Fact]
    public async Task IdenticalDirectSavesKeepVersionsAndDraftsAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var op = host.Client(host.OperatorToken);
        var admin = host.Admin;
        var state = admin.Read();
        var member = Assert.Single(state.Assignments);
        var grant = Assert.Single(state.Grants);
        var editor = host.Resolve<IPolicyEditor>();
        var draft = editor.Stage(state.Revision, [new(member with { Project = new("OPS") }, null, null, [], null, true)]);
        var input = new { role = "reporting", source = "jira", tool = "read", rules = Array.Empty<object>() };
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync("/api/grant", input)).StatusCode);
        admin.Assign(member, true);
        admin.Review(grant.Tool.Id, false, []);
        var latest = admin.Read();
        Assert.Equal(state.Revision, latest.Revision);
        Assert.Equal(member.Version, Assert.Single(latest.Assignments).Version);
        Assert.Equal(grant.Version, Assert.Single(latest.Grants).Version);
        editor.Publish(draft.Id);
        Assert.Equal(2, admin.Read().Assignments.Length);
    }

    [Fact]
    public async Task FirstConditionalEditWinsEvenWhenTheSecondNarrowsAccessAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var op = host.Client(host.OperatorToken);
        var condition = new { revision = host.Admin.Read().Revision, create = false };
        var grant = new { role = "reporting", source = "jira", tool = "read", rules = Array.Empty<object>(), condition, expires = "2099-12-17T17:01:02Z" };
        var replies = await Task.WhenAll(op.PostAsJsonAsync("/api/grant", grant),
            op.PostAsJsonAsync("/api/grant", grant with { expires = "2098-12-17T17:01:02Z" }));
        Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.Conflict);
    }
}
