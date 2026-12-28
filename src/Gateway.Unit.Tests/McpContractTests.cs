using System.Text.Json;

using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class McpContractTests
{
    [Fact]
    public void DiscoveryAndCallRoundTripPreserveExactNamesAndNumericTokens()
    {
        var tool = _codec.Decode(new("orders"), new Tool
        {
            Name = "read",
            InputSchema = JsonElement.Parse("""
                {"type":"object","properties":{"active":{"type":"boolean"},"count":{"type":"number"}},
                 "required":["active"]}
                """)
        }, _key);
        Assert.Equal("active", Assert.Single(tool.Required).Value);
        Assert.Equal(2, tool.Parameters.Length);
        Assert.Equal("orders__read", _codec.Encode(tool).Name);
        var request = _codec.Request(tool.Id.Name, [
            new(new("count"), "1.0000000000000001", TypeCode.Decimal),
            new(new("active"), "true", TypeCode.Boolean),
            new(new("memo"), "true", TypeCode.String)]);
        Assert.Equal("read", request.Name);
        var args = _codec.Parse(request);
        Assert.Equal("1.0000000000000001", args.Single(a => a.Name.Value == "count").Value);
        Assert.Equal(TypeCode.Boolean, args.Single(a => a.Name.Value == "active").Kind);
        Assert.Equal(TypeCode.String, args.Single(a => a.Name.Value == "memo").Kind);
        Assert.Empty(_codec.Parse(new() { Name = "read" }));
        Assert.True(_codec.Parse(new()
        {
            Name = "read",
            Arguments = new Dictionary<string, JsonElement> { ["bad name"] = JsonElement.Parse("1") }
        }).IsDefault);
    }

    [Theory]
    [InlineData("marker", "", """{"type":"object"}""")]
    [InlineData("read", "marker", """{"type":"object"}""")]
    [InlineData("read", "", """{"type":"object","marker":false}""")]
    [InlineData("read", "", """{"type":"object","values":[1,["marker"]]}""")]
    [InlineData("read", "", """{"type":"object","required":["missing"]}""")]
    [InlineData("read", "", """{"type":"object","properties":{"a":{},"a":{}}}""")]
    public void DiscoveryRejectsSecretBearingAndAmbiguousDefinitions(
        string name, string description, string schema)
    {
        var tool = new Tool
        {
            Name = name,
            Description = description,
            InputSchema = JsonElement.Parse(schema)
        };
        Assert.Throws<ServiceException>(() => _codec.Decode(new("jira"), tool, _key));
    }

    [Fact]
    public void StructuredFallbackWithholdsNestedSecretsAndOversizedUtf8()
    {
        var content = new CallToolResult { Content = [], StructuredContent = JsonElement.Parse("[1]") };
        Assert.Equal("[1]", _codec.Reply(content, _key, []).Text);
        Assert.True(_codec.Reply(content, _key, [new("title")]).Withheld);
        var hidden = new CallToolResult
        {
            Content = [],
            StructuredContent = JsonElement.Parse("""{"title":["marker"]}""")
        };
        Assert.True(_codec.Reply(hidden, _key, []).Withheld);
        Assert.True(_codec.Reply(hidden, _key, [new("title")]).Withheld);
        foreach (var text in new[] { "prefix marker", new string('é', 32769) })
        {
            var result = new CallToolResult { Content = [new TextContentBlock { Text = text }] };
            Assert.True(_codec.Reply(result, _key, []).Withheld);
        }
        var error = new CallToolResult { Content = [], IsError = true };
        Assert.True(_codec.Reply(error, _key, []).Failed);
    }

    private readonly ToolCodec _codec = new();
    private readonly ServiceKey _key = new("marker");
}
