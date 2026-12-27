using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class SuiteTests
{
    [Fact]
    public async Task PersistsBoundedSyntheticExamplesAndRejectsStaleVersionsAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        using var admin = host.Client(host.OperatorToken);
        using var reader = host.Client(host.Admin.Issue(new(new("viewer"), "ReadOnly")));
        var samples = new[] { new { agent = "reports", tool = "jira__read",
            arguments = new { project = "CORE", priority = 1, urgent = true }, expected = "Deny" } };
        var body = new { name = "test", version = 0, required = false, cases = samples };
        const string url = "/api/suites";
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(url, body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(url, body with
        { cases = Enumerable.Repeat(samples[0], 33).ToArray() })).StatusCode);
        Assert.True((await admin.PostAsJsonAsync(url, body)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(url, body)).StatusCode);
        await host.RestartAsync();
        using var next = host.Client(host.OperatorToken);
        var saved = Assert.Single((await next.GetFromJsonAsync<SuiteRequest[]>(url))!);
        Assert.Equal(1, saved.Version);
        Assert.True(saved.Cases[0].Arguments.GetProperty("urgent").GetBoolean());
        Assert.Equal(1, saved.Cases[0].Arguments.GetProperty("priority").GetInt32());
        Assert.True((await next.PostAsJsonAsync(url, saved with { Required = true })).IsSuccessStatusCode);
        Assert.Equal(2, host.Admin.Suites().Single().Version);
    }
}
