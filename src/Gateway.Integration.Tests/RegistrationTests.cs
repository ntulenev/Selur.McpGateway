using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class RegistrationTests
{
    [Theory]
    [InlineData("agents/reports")]
    [InlineData("services/jira")]
    public async Task RemovalIsBoundToTheObservedRegistrationAsync(string target)
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var op = host.Client(host.OperatorToken);
        var path = "/api/" + target;
        var original = host.Admin.Read().Revision;
        var stale = path + "?revision=" + original;
        Assert.Equal(HttpStatusCode.NoContent, (await op.DeleteAsync(stale)).StatusCode);

        var state = host.Admin.Read();
        var editor = host.Resolve<IPolicyEditor>();
        var draft = editor.Stage(state.Revision, state.Agents.IsEmpty
            ? [new(null, new(new("jira"), new("read")), new("other"), [], null, true)]
            : [new(new(new("reports"), new("other"), new("OPS")), null, null, [], null, true)]);
        Assert.Equal(HttpStatusCode.Conflict, (await op.DeleteAsync(path)).StatusCode);
        Assert.Equal(state.Revision, host.Admin.Read().Revision);
        editor.Publish(draft.Id);

        if (state.Agents.IsEmpty)
        {
            host.Accounts.Create(new("reports"));
            host.Admin.Assign(new(new("reports"), new("replacement"), new("NEW")), true);
        }
        else
        {
            await using var replacement = new SyntheticService("jira");
            await replacement.StartAsync();
            await host.Catalog.ConnectAsync(new(new("jira"), new(replacement.Endpoint)),
                new(replacement.Key), default);
            host.Admin.Allow(new("replacement"), new(new("jira"), new("read")), []);
        }
        var fresh = host.Admin.Read();
        Assert.Equal(HttpStatusCode.Conflict, (await op.DeleteAsync(stale)).StatusCode);
        Assert.Equal(fresh.Revision, host.Admin.Read().Revision);
        Assert.Single(host.Admin.Read().Agents);
        Assert.Single(host.Admin.Read().Services);
        Assert.Equal(HttpStatusCode.NoContent,
            (await op.DeleteAsync(path + "?revision=" + fresh.Revision)).StatusCode);
    }

    [Fact]
    public async Task OperatorRecreationRequiresANewConfirmationAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        using var op = host.Client(host.OperatorToken);
        var account = new OperatorAccount(new("auditor"), OperatorAccount.READ);
        host.Accounts.Issue(account);
        var people = await op.GetFromJsonAsync<JsonElement[]>("/api/operators");
        var registration = Assert.Single(people!).GetProperty("registration").GetString();
        var path = "/api/operators/auditor?registration=" + registration;
        Assert.Equal(HttpStatusCode.NoContent, (await op.DeleteAsync(path)).StatusCode);
        host.Accounts.Issue(account);
        var revision = host.Admin.Read().Revision;
        Assert.Equal(HttpStatusCode.Conflict, (await op.DeleteAsync(path)).StatusCode);
        Assert.Equal(revision, host.Admin.Read().Revision);
        Assert.NotEqual(registration, Assert.Single(host.Accounts.Operators()).Registration);
    }

    [Fact]
    public async Task OutdatedManagementFormsCannotMutateRegistrationsAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var op = host.Client(host.OperatorToken);
        var revision = host.Admin.Read().Revision;
        host.Accounts.Create(new("other"));
        var latest = host.Admin.Read().Revision;
        var requests = jira.Requests;
        foreach (var path in new[]
        {
            "agents/reports/budget/5", "agents/reports/suspension/true", "agents/reports/rotate",
            "agents/reports/handover", "services/jira/capacity/5", "services/jira/suspension/true",
            "services/jira/monitor/30", "refresh"
        })
        {
            var body = new { source = "jira", key = jira.Key, until = DateTimeOffset.UtcNow.AddMinutes(10) };
            var result = await op.PostAsJsonAsync("/api/" + path + "?revision=" + revision, body);
            Assert.Equal(HttpStatusCode.Conflict, result.StatusCode);
        }
        Assert.Equal(requests, jira.Requests);
        Assert.Equal(latest, host.Admin.Read().Revision);
        Assert.Equal(0, host.Catalog.Monitor(new("jira")).Minutes);
        Assert.Equal(HttpStatusCode.NoContent,
            (await op.PostAsJsonAsync("/api/agents/reports/budget/5?revision=" + latest, new { })).StatusCode);
    }
}
