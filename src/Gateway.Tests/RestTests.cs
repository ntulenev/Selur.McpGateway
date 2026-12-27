using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class RestTests
{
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
        rest.Run(async context =>
        {
            Interlocked.Increment(ref calls);
            Assert.Equal("Bearer " + key, context.Request.Headers.Authorization.ToString());
            Assert.Equal("/projects/CORE/summary", context.Request.Path);
            await context.Response.WriteAsJsonAsync(new { project = "CORE", openCount = missing ? (int?)null : 5, internalNote = key });
        });
        await rest.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var admin = host.Admin;
        var token = admin.Create(new("reports"));
        var route = JsonSerializer.Deserialize<JsonElement>(Fixture).GetProperty("paths").EnumerateObject().Single();
        var operation = route.Value.GetProperty("get").GetProperty("operationId").GetString()!;
        var mapping = new RestBinding(operation, route.Name, "project", ["project", "openCount"],
            """{"type":"object","properties":{"project":{"type":"string"}},"required":["project"]}""");
        var source = new SourceId("tracker");
        await admin.ConnectAsync(new(source, new(new Uri(rest.Urls.Single()))) { Binding = mapping }, new(key), default);
        admin.Assign(new(new("reports"), new("reporting"), new("CORE")), true);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        async Task<string> ReadAsync(string project)
        {
            var result = await client.CallToolAsync("tracker__summary", new Dictionary<string, object?> { ["project"] = project });
            return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        }
        Assert.Empty(await client.ListToolsAsync());
        Assert.Equal("Access denied.", await ReadAsync("CORE"));
        var tool = new ToolId(source, new("summary"));
        admin.Allow(new("reporting"), tool, []);
        Assert.Single(await client.ListToolsAsync());
        Assert.Equal("Access denied.", await ReadAsync("OTHER"));
        Assert.Equal(0, calls);
        Assert.Equal("""{"openCount":5,"project":"CORE"}""", await ReadAsync("CORE"));
        Assert.Equal(1, calls);
        key = Guid.NewGuid().ToString("N");
        await admin.RefreshAsync(source, new(key), default);
        missing = true;
        Assert.Equal("Service response withheld.", await ReadAsync("CORE"));
        Assert.Equal("Response withheld", admin.History()[0].Outcome);
        admin.Deny(new("reporting"), tool);
        Assert.Equal("Access denied.", await ReadAsync("CORE"));
        Assert.Equal(2, calls);
        host.AssertNotPersisted(key);
        Assert.DoesNotContain(key, host.Logs.Entries);
    }

    internal static string Fixture => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "tracker.json"));
}
