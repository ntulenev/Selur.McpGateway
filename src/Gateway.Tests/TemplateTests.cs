using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class TemplateTests
{
    [Fact]
    public async Task ExportsOnlySelectedMcpGrantsWithNoConnectionOrAssignmentAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        using var reader = host.Client(host.Admin.Issue(new(new("reader"), "ReadOnly")));
        var requests = jira.Requests;
        var revision = host.Admin.Read().Revision;
        const string url = "/api/role-templates/export";
        var selection = new { role = "reporting", tools = new[] { "jira__read" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(url, selection)).StatusCode);
        var response = await admin.PostAsJsonAsync(url, selection);
        var json = await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        foreach (var secret in new[] { jira.Key, jira.Endpoint.Host, "reports", "CORE", "Original", "transition" })
            Assert.DoesNotContain(secret, json);
        var template = (await response.Content.ReadFromJsonAsync<RoleTemplate>())!;
        Assert.Equal(1, template.Version);
        Assert.Equal("9818CF3CA67759A00414E4D8F25F58E7744B4BE10B34E3F422698D5A8040B9AB", Assert.Single(template.Grants).SchemaSha256);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(url,
            selection with { tools = ["jira__read", "jira__read"] })).StatusCode);
        Assert.Equal(revision, host.Admin.Read().Revision);
        Assert.Equal(requests, jira.Requests);
    }
}
