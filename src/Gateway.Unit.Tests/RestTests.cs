using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class RestTests
{
    [Fact]
    public void RejectsUnboundedOrAmbiguousDocuments()
    {
        Assert.Throws<ConflictException>(() => OpenApiReader.Inspect(new string('x', 262145)));
        Assert.Throws<ConflictException>(() => OpenApiReader.Inspect("""{"$ref":"external"}"""));
        Assert.Throws<ArgumentException>(() => OpenApiReader.Inspect("""{"paths":{},"paths":{}}"""));
        Assert.Throws<ConflictException>(() => OpenApiReader.Inspect("""
            {"openapi":"3.1.0","paths":{"/a":{"get":{"operationId":"same"}},"/b":{"get":{"operationId":"Same"}}}}
            """));
        Assert.NotNull(Assert.Single(OpenApiReader.Inspect(Fixture.Replace("\"get\"", "\"delete\""))).Reason);
        Assert.NotNull(Assert.Single(OpenApiReader.Inspect(Fixture.Replace("/projects", "//other"))).Reason);
        var request = new ImportRequest(Fixture, "tracker", "https://example.test", "summary", "project", ["hidden"], null, 0);
        Assert.Throws<ArgumentException>(() => request.Bind());
    }

    private static string Fixture => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "tracker.json"));
}
