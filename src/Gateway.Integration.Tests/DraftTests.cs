using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class DraftTests
{
    [Fact]
    public async Task ComparesBothRevisionsWithoutContactingServicesAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        using var other = host.Client(host.Accounts.Issue(new(new("other"), "Administrator")));
        var reader = host.Accounts.Issue(new(new("viewer"), "ReadOnly"));
        using var viewer = host.Client(reader);
        var independent = host.Accounts.Create(new("independent"));
        host.Admin.Assign(new(new("independent"), new("audit"), new("CORE")), true);
        host.Admin.Allow(new("audit"), new(new("jira"), new("read")), []);
        var before = jira.Requests;
        var edit = new
        {
            kind = "grant",
            enabled = false,
            grant = new { role = "reporting", source = "jira", tool = "read", rules = Array.Empty<object>() }
        };
        var body = new { revision = host.Admin.Read().Revision, edits = new[] { edit } };
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/drafts", body)).StatusCode);
        var draft = await (await admin.PostAsJsonAsync("/api/drafts", body)).Content.ReadFromJsonAsync<PolicyPreviewResponse>();
        Assert.Contains("Loses · reports / CORE / jira__read", draft!.Impact);
        var path = "/api/drafts/" + draft.Id;
        var example = new { agent = "reports", tool = "jira__read", arguments = new { project = "CORE" } };
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsJsonAsync(path + "/test", example)).StatusCode);
        var comparison = await admin.PostAsJsonAsync(path + "/test", example);
        var sample = await comparison.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.True(sample.GetProperty("before").GetBoolean());
        Assert.False(sample.GetProperty("after").GetBoolean());
        Assert.Equal("No applicable grant", sample.GetProperty("afterReason").GetString());
        Assert.Equal(before, jira.Requests);
        await using var agent = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(agent, "jira"));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync(path + "/publish", null)).StatusCode);
        Assert.Equal("Publish policy", host.Audit.Changes()[0].Action);
        Assert.Equal("Access denied.", await GatewayTests.ReadAsync(agent, "jira"));
        await using var second = await GatewayTests.ClientAsync(host.Endpoint, independent);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(second, "jira"));
        var reverse = await (await admin.PostAsync(path + "/reverse", null)).Content.ReadFromJsonAsync<PolicyPreviewResponse>();
        Assert.Contains("Gains", Assert.Single(reverse!.Impact));
        Assert.Equal("Access denied.", await GatewayTests.ReadAsync(agent, "jira"));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync("/api/drafts/" + reverse.Id + "/publish", null)).StatusCode);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(agent, "jira"));
        var fresh = await (await admin.PostAsJsonAsync("/api/drafts", body with { revision = host.Admin.Read().Revision }))
            .Content.ReadFromJsonAsync<PolicyPreviewResponse>();
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsJsonAsync("/api/deny",
            new { role = "reporting", source = "jira", tool = "read" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsync("/api/drafts/" + fresh!.Id + "/publish", null)).StatusCode);
        await host.RestartAsync();
        await using var after = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("Access denied.", await GatewayTests.ReadAsync(after, "jira"));
    }

    [Fact]
    public async Task RechecksPendingReviewsAndDeadlinesForCombinedEditsAsync()
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var tool = new ToolId(new("jira"), new("read"));
        host.Admin.Review(tool, true);
        var editor = host.Resolve<IPolicyEditor>();
        var state = host.Admin.Read();
        var end = clock.Now.AddMinutes(2);
        var member = state.Assignments.Single() with { Expires = end };
        PolicyPreview Stage()
        {
            return editor.Stage(state.Revision, [
            new(member, null, null, [], null, true), new(null, tool, null, [], null, false)]);
        }

        var first = Stage();
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        Assert.Throws<ConflictException>(() => editor.Publish(first.Id));
        var second = Stage();
        Assert.Single(second.Approvals);
        Assert.Equal(end, second.Until);
        clock.Now = end;
        Assert.Throws<ConflictException>(() => editor.Publish(second.Id));
        Assert.Null(Assert.Single(host.Admin.Read().Assignments).Expires);
        Assert.Equal(state.Revision, host.Admin.Read().Revision);
    }

    [Fact]
    public async Task MissingEditIntentCannotReplaceAnExistingComparisonAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        var revision = host.Admin.Read().Revision;
        var assignment = new { agent = "reports", role = "reporting", project = "CORE" };
        var remove = new { kind = "assignment", enabled = false, assignment };
        const string url = "/api/drafts";
        using var response = await admin.PostAsJsonAsync(url, new { revision, edits = new[] { remove } });
        var draft = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PolicyPreviewResponse>();
        Assert.Contains("Loses", Assert.Single(draft!.Impact));

        var incomplete = new { kind = "assignment", assignment };
        var grant = new { role = "reporting", source = "jira", tool = "read", rules = Array.Empty<object>() };
        var review = new { source = "jira", tool = "read" };
        foreach (var edits in new object[][]
        {
            [incomplete],
            [remove, new { kind = "grant", grant }],
            [new { kind = "review", enabled = false, review }]
        })
        {
            using var invalid = await admin.PostAsJsonAsync(url, new { revision, edits });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        Assert.Equal(revision, host.Admin.Read().Revision);
        (await admin.PostAsync($"{url}/{draft.Id}/publish", null)).EnsureSuccessStatusCode();
        Assert.Empty(host.Admin.Read().Assignments);
    }

    [Fact]
    public async Task RepeatedControlsCannotExpireReviewsOrReplaceStagedWorkAsync()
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
        var state = host.Admin.Read();
        var history = host.Audit.Changes();
        var editor = host.Resolve<IPolicyEditor>();
        var draft = editor.Stage(state.Revision,
            [new(new(new("reports"), new("other"), new("OPS")), null, null, [], null, true)]);
        using var admin = host.Client(host.OperatorToken);
        var control = new { source = "jira", tool = "read", review = true };
        var edits = new[] { new { kind = "review", enabled = true, review = control } };
        var request = new { state.Revision, edits };
        using var same = await admin.PostAsJsonAsync("/api/drafts", request);
        Assert.Equal(HttpStatusCode.Conflict, same.StatusCode);
        Assert.Contains("No policy changes", await same.Content.ReadAsStringAsync());
        Assert.Equal(approval.Id, Assert.Single(host.Reviews.Waiting(false)).Id);
        host.Reviews.Decide(approval.Id, true, new("Verified"));
        using var again = await admin.PostAsJsonAsync("/api/drafts", request);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("Approved", Assert.Single(host.Reviews.Approvals()).Status);
        Assert.Equal(state.Revision, host.Admin.Read().Revision);
        Assert.Equal(history.ToArray(), host.Audit.Changes().ToArray());
        editor.Publish(draft.Id);
        Assert.Equal(state.Revision + 1, host.Admin.Read().Revision);
    }

    [Fact]
    public async Task MixedDraftWritesAndReversesOnlyChangedTargetsAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        var state = host.Admin.Read();
        var member = Assert.Single(state.Assignments);
        var grant = Assert.Single(state.Grants);
        var editor = host.Resolve<IPolicyEditor>();
        var unused = new PolicyEdit(member with { Role = new("unused") }, null, null, [], null, true);
        var preview = editor.Stage(state.Revision, [
            new(member, null, null, [], null, true),
            new(null, grant.Tool.Id, grant.Role, grant.Rules, null, true),
            new(null, grant.Tool.Id, null, [], null, false),
            new(member with { Project = new("absent") }, null, null, [], null, false),
            new(null, grant.Tool.Id, new("absent"), [], null, false),
            unused]);
        Assert.Empty(preview.Impact);
        Assert.Equal(unused.Summary, Assert.Single(preview.Changes));
        editor.Publish(preview.Id);
        var current = host.Admin.Read();
        Assert.Equal(state.Revision + 1, current.Revision);
        Assert.Contains(current.Assignments, a => a.Version == member.Version);
        Assert.Equal(grant.Version, Assert.Single(current.Grants).Version);
        var revision = Assert.Single(editor.History(new(Revision: current.Revision)));
        Assert.Equal(unused.Key, Assert.Single(revision.Changes).After.Edit.Key);
        var reverse = editor.Reverse(preview.Id);
        Assert.Single(reverse.Changes);
        editor.Publish(reverse.Id);
        Assert.Equal(member.Version, Assert.Single(host.Admin.Read().Assignments).Version);
    }
}
