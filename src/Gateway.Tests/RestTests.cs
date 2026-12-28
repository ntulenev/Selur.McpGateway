using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class RestTests
{
    [Fact]
    public async Task ApprovalHistoryRetainsImportedFieldsAcrossRestartAndReimportAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        var request = new ImportRequest(Fixture, "tracker", "http://127.0.0.1:58331", "summary",
            "project", ["project", "openCount"], Guid.NewGuid().ToString("N"), host.Admin.Read().Revision);
        using var op = host.Client(host.OperatorToken);
        (await op.PostAsJsonAsync("/api/openapi", request)).EnsureSuccessStatusCode();
        host.Admin.Review(new(new("tracker"), new("summary")), true);
        var revision = host.Admin.Read().Revision;
        await host.RestartAsync();
        using var next = host.Client(host.OperatorToken);
        var changed = request with { Fields = ["project"], Key = null, Revision = revision };
        (await next.PostAsJsonAsync("/api/openapi", changed)).EnsureSuccessStatusCode();
        using var history = JsonDocument.Parse(await next.GetStringAsync("/api/policy-history?revision=" + revision));
        var entry = history.RootElement[0].GetProperty("changes")[0];
        Assert.True(entry.GetProperty("supportsReversal").GetBoolean());
        foreach (var side in new[] { "before", "after" })
        {
            var point = entry.GetProperty(side).Deserialize<PolicyPointResponse>(JsonSerializerOptions.Web)!;
            Assert.False(point.TrustedText);
            Assert.Equal(new[] { "openCount", "project" }, point.Projection);
        }
    }

    [Fact]
    public async Task MapsLocalSummaryAndDeniesSubstitutionBeforeHttpAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        await using var rest = builder.Build();
        var key = Guid.NewGuid().ToString("N");
        var calls = 0;
        var missing = false;
        var responseStatus = StatusCodes.Status200OK;
        rest.Run(async context =>
        {
            Interlocked.Increment(ref calls);
            Assert.Equal("Bearer " + key, context.Request.Headers.Authorization.ToString());
            Assert.Equal("/projects/CORE/summary", context.Request.Path);
            context.Response.StatusCode = responseStatus;
            if (responseStatus == StatusCodes.Status204NoContent)
                return;
            await context.Response.WriteAsJsonAsync(new { project = "CORE", openCount = missing ? (int?)null : 5, internalNote = key });
        });
        await rest.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = host.Accounts.Create(new("reports"));
        using var op = host.Client(host.OperatorToken);
        var source = new SourceId("tracker");
        var request = new ImportRequest(Fixture, source.Value, rest.Urls.Single(), "summary", "project",
            ["project", "openCount"], key, host.Admin.Read().Revision);
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync("/api/openapi", request)).StatusCode);
        host.Admin.Assign(new(new("reports"), new("reporting"), new("CORE")), true);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        async Task<string> ReadAsync(string project)
        {
            var result = await client.CallToolAsync("tracker__summary", new Dictionary<string, object?> { ["project"] = project });
            return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        }
        Assert.Empty(await client.ListToolsAsync());
        Assert.Equal("Access denied.", await ReadAsync("CORE"));
        var tool = new ToolId(source, new("summary"));
        host.Admin.Allow(new("reporting"), tool, []);
        Assert.Single(await client.ListToolsAsync());
        Assert.Equal("Access denied.", await ReadAsync("OTHER"));
        Assert.Equal(0, calls);
        Assert.Equal("""{"openCount":5,"project":"CORE"}""", await ReadAsync("CORE"));
        Assert.Equal(1, calls);
        int[] incomplete =
        [
            StatusCodes.Status202Accepted,
            StatusCodes.Status204NoContent,
            StatusCodes.Status206PartialContent
        ];
        foreach (var status in incomplete)
        {
            responseStatus = status;
            Assert.Equal("Tool execution failed.", await ReadAsync("CORE"));
            Assert.Equal("Failed", host.Audit.History()[0].Outcome);
        }
        responseStatus = StatusCodes.Status200OK;
        key = Guid.NewGuid().ToString("N");
        await host.Catalog.RefreshAsync(source, new(key), default);
        missing = true;
        Assert.Equal("Service response withheld.", await ReadAsync("CORE"));
        Assert.Equal("Response withheld", host.Audit.History()[0].Outcome);
        var changed = request with { Document = Fixture.Replace("/projects", "/boards"), Key = null, Revision = host.Admin.Read().Revision };
        var preview = await op.PostAsJsonAsync("/api/openapi/preview", changed);
        Assert.Contains("reporting", await preview.Content.ReadAsStringAsync());
        Assert.Single(host.Admin.Read().Grants);
        Assert.Equal(HttpStatusCode.Conflict, (await op.PostAsJsonAsync("/api/openapi", changed with { Revision = 0 })).StatusCode);
        Assert.Single(host.Admin.Read().Grants);
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync("/api/openapi", changed)).StatusCode);
        Assert.Empty(host.Admin.Read().Grants);
        Assert.Equal("Access denied.", await ReadAsync("CORE"));
        Assert.Equal(2 + incomplete.Length, calls);
        host.AssertNotPersisted(key);
        Assert.DoesNotContain(key, host.Logs.Entries);
    }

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

    internal static string Fixture => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "tracker.json"));
}
