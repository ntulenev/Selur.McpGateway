using System.Text.Json;

using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Gateway.Unit.Tests;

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
}
