using System.Text.Json;

using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class TemplateTests
{
    [Theory]
    [InlineData("\"values\":[\"Done\",null]", "")]
    [InlineData("\"values\":null", "")]
    [InlineData("\"values\":[null]", "")]
    [InlineData("\"values\":[],\"values\":[\"Done\"]", "")]
    [InlineData("\"other\":[]", "")]
    [InlineData("\"values\":[]", ",\"extra\":true")]
    [InlineData("\"values\":[]", ",\"version\":1")]
    public void StrictImportRejectsAmbiguousOrIncompleteFiles(string values, string extra)
    {
        var file = $$$"""
            {"version":1,"role":"source","grants":[{
              "tool":"jira__move","schemaSha256":"hash","review":true,
              "projection":[],"rules":[{"name":"status",{{{values}}}}],"expires":null
            }]{{{extra}}}}
            """;
        var request = new TemplateImport(JsonSerializer.Deserialize<JsonElement>(file),
            "target", [], []);
        Assert.Throws<ArgumentException>(() => request.Read());
    }
}
