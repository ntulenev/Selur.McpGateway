using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

using ModelContextProtocol.Client;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class TransitionTests
{
    [Theory]
    [InlineData(0, "Failed")]
    [InlineData(202, "Outcome unknown")]
    [InlineData(204, "Outcome unknown")]
    [InlineData(206, "Outcome unknown")]
    public async Task OneApprovedDispatchSurvivesAnUncertainResponseAsync(int statusCode, string expected)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        await using var rest = builder.Build();
        var key = Guid.NewGuid().ToString("N");
        var effects = new ConcurrentDictionary<string, string>();
        var attempts = 0;
        var lookups = 0;
        var lookupStatus = StatusCodes.Status200OK;
        rest.Run(async context =>
        {
            Assert.Equal("Bearer " + key, context.Request.Headers.Authorization.ToString());
            if (context.Request.Method == "GET")
            {
                Interlocked.Increment(ref lookups);
                var id = Assert.Single(effects).Key;
                Assert.Equal("/operations/" + id, context.Request.Path);
                context.Response.StatusCode = lookupStatus;
                if (lookupStatus == StatusCodes.Status204NoContent)
                    return;
                await context.Response.WriteAsJsonAsync(new { reference = id, outcome = effects[id], hidden = key });
                return;
            }
            Interlocked.Increment(ref attempts);
            Assert.Equal("POST", context.Request.Method);
            Assert.Equal("/projects/CORE/transition", context.Request.Path);
            var reference = context.Request.Headers["Idempotency-Key"].ToString();
            Assert.True(Guid.TryParseExact(reference, "N", out _));
            var body = await context.Request.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Done", body.GetProperty("status").GetString());
            effects.TryAdd(reference, "Applied");
            if (statusCode == 0)
                context.Abort();
            else
            {
                context.Response.StatusCode = statusCode;
                if (statusCode != StatusCodes.Status204NoContent)
                    await context.Response.WriteAsJsonAsync(new { status = "Queued" });
            }
        });
        await rest.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = host.Accounts.Create(new("developer"));
        using var op = host.Client(host.OperatorToken);
        var fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "transition.json"));
        var request = new ImportRequest(fixture, "tracker", rest.Urls.Single(), "transition", "project",
            ["status"], key, host.Admin.Read().Revision);
        Assert.Throws<ConflictException>(() => request.Bind());
        request = request with { ConfirmWrite = true };
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync("/api/openapi", request)).StatusCode);
        var tool = new ToolId(new("tracker"), new("transition"));
        Assert.Throws<ConflictException>(() => host.Admin.Review(tool, false));
        Assert.Throws<ArgumentException>(() => host.Admin.Allow(new("dev"), tool, [new(new("status"), [])]));
        host.Admin.Allow(new("dev"), tool, [new(new("status"), ["Open", "Done"])]);
        host.Admin.Assign(new(new("developer"), new("dev"), new("CORE")), true);
        await using var first = await GatewayTests.ClientAsync(host.Endpoint, token);
        await using var second = await GatewayTests.ClientAsync(host.Endpoint, token);
        static async Task AttemptAsync(McpClient client, string project = "CORE", string status = "Done")
        {
            var reply = await client.CallToolAsync("tracker__transition",
                new Dictionary<string, object?> { ["project"] = project, ["status"] = status });
            Assert.True(reply.IsError);
        }
        await AttemptAsync(first);
        var review = Assert.Single(host.Reviews.Approvals());
        host.Reviews.Decide(review.Id, true, new("Verified"));
        await AttemptAsync(first, "OTHER");
        await AttemptAsync(first, "CORE", "Open");
        Assert.Equal(0, attempts);
        await Task.WhenAll(AttemptAsync(first), AttemptAsync(second));
        Assert.Equal(1, attempts);
        var operation = Assert.Single(effects).Key;
        Assert.Equal(operation, host.Audit.Timeline(review.Id.Value.ToString("N")).Dispatch);
        Assert.Equal(expected, host.Audit.Timeline(operation).Outcome);
        Assert.Equal(operation, Assert.Single(host.Audit.Search(null, null, true)).Correlation);
        await host.RestartAsync();
        Assert.True(host.Audit.Timeline(operation).Unresolved);
        var pending = host.Reviews.Approvals().First(a => a.Status == "Waiting");
        host.Reviews.Decide(pending.Id, true, new("Verified"));
        using var reconnected = host.Client(host.OperatorToken);
        var check = "/api/audit/" + operation + "/lookup";
        Assert.Equal(0, lookups);
        var lookup = await reconnected.PostAsync(check, null);
        Assert.Equal("""{"outcome":"Applied"}""", await lookup.Content.ReadAsStringAsync());
        int[] incomplete =
        [
            StatusCodes.Status202Accepted,
            StatusCodes.Status204NoContent,
            StatusCodes.Status206PartialContent
        ];
        foreach (var status in incomplete)
        {
            lookupStatus = status;
            var result = await reconnected.PostAsync(check, null);
            Assert.Equal("""{"outcome":"Still unknown"}""",
                await result.Content.ReadAsStringAsync());
        }
        Assert.Equal(1 + incomplete.Length, lookups);
        Assert.Equal(1, attempts);
        Assert.True(host.Audit.Timeline(operation).Unresolved);
        var replacement = request with
        {
            Document = fixture.Replace("/projects", "/boards"),
            Key = null,
            Revision = host.Admin.Read().Revision
        };
        Assert.Equal(HttpStatusCode.NoContent, (await reconnected.PostAsJsonAsync("/api/openapi", replacement)).StatusCode);
        await using var after = await GatewayTests.ClientAsync(host.Endpoint, token);
        await AttemptAsync(after);
        Assert.Equal(1, attempts);
        Assert.Empty(host.Admin.Read().Grants);
        Assert.Equal(HttpStatusCode.Conflict, (await reconnected.PostAsync(check, null)).StatusCode);
        Assert.Equal(1 + incomplete.Length, lookups);
    }
}
