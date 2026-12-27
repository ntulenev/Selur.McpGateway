using System.Text.Json;

using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class ResponseTests
{
    [Fact]
    public void ReleasesOnlyExplicitScalarFields()
    {
        var codec = new ToolCodec();
        var key = new ServiceKey("private-marker");
        var result = new CallToolResult
        {
            Content = [new TextContentBlock { Text = "ignored text including private-marker" }],
            StructuredContent = JsonSerializer.SerializeToElement(new
            {
                issue = "CORE-1",
                hidden = key.Value,
                nested = new { issue = "unsafe" }
            })
        };
        Assert.Equal("{\"issue\":\"CORE-1\"}", codec.Reply(result, key, [new("issue")]).Text);
        foreach (var name in new[] { "missing", "hidden", "nested" })
        {
            Assert.True(codec.Reply(result, key, [new(name)]).Withheld);
        }
        Assert.True(codec.Reply(new CallToolResult
        {
            Content = [new TextContentBlock { Text = new string('x', 65537) }]
        }, key, []).Withheld);
    }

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
        Assert.Equal("Response withheld", Assert.Single(host.Admin.History()).Outcome);
    }
}
