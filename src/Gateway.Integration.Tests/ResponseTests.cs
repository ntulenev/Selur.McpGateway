using System.Text.Json;

using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class ResponseTests
{
    [Fact]
    public async Task PersistsAProjectionAndReportsWithheldResponsesAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        host.Admin.Review(new(new("jira"), new("read")), false, [new("issue")]);
        await host.RestartAsync();
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("Service response withheld.", await GatewayTests.ReadAsync(client, "jira"));
        Assert.Equal("Response withheld", Assert.Single(host.Audit.History()).Outcome);
    }
}
