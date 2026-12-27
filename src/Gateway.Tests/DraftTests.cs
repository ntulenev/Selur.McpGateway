using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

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
        using var other = host.Client(host.Admin.Issue(new(new("other"), "Administrator")));
        var reader = host.Admin.Issue(new(new("viewer"), "ReadOnly"));
        using var viewer = host.Client(reader);
        var before = jira.Requests;
        var edit = new { kind = "grant", enabled = false,
            grant = new { role = "reporting", source = "jira", tool = "read", rules = Array.Empty<object>() } };
        var body = new { revision = host.Admin.Read().Revision, edits = new[] { edit } };
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/drafts", body)).StatusCode);
        var draft = await (await admin.PostAsJsonAsync("/api/drafts", body)).Content.ReadFromJsonAsync<PolicyPreview>();
        Assert.Contains("Loses · reports / CORE / jira__read", draft!.Impact);
        var path = "/api/drafts/" + draft.Id;
        var example = new { agent = "reports", tool = "jira__read", arguments = new { project = "CORE" } };
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsJsonAsync(path + "/test", example)).StatusCode);
        var comparison = await admin.PostAsJsonAsync(path + "/test", example);
        Assert.Equal("""{"before":true,"after":false}""", await comparison.Content.ReadAsStringAsync());
        Assert.Equal(before, jira.Requests);
        await using var agent = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(agent, "jira"));
    }
}
