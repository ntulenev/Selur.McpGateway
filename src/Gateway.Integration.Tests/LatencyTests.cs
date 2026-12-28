using System.Diagnostics;

using System.Net.Http.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

using ModelContextProtocol.Client;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Persistence;
using Selur.McpGateway.Transport.Contracts;

using Xunit.Abstractions;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class LatencyTests
{
    public LatencyTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    [Trait("Category", "Measurement")]
    public async Task MeasureLocalComparisonAndHistoryAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        var editor = host.Resolve<IPolicyEditor>();
        var requests = jira.Requests;
        editor.Pin("reports", new("reporting"), host.Admin.Read().Revision, 0);
        var initial = host.Admin.Read().Revision;
        for (var index = 0; index < 100; index++)
            host.Admin.Assign(new(new("reports"), new("reporting"), new("PROJECT" + index)), true);
        host.Admin.Deny(new("reporting"), new(new("jira"), new("read")));
        var samples = new List<double>();
        for (var index = -5; index < 100; index++)
        {
            var start = Stopwatch.GetTimestamp();
            var compared = editor.CompareRole("reports", 1);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Assert.Single(compared.Differences);
            if (index >= 0)
                samples.Add(elapsed);
        }
        using var connection = host.Resolve<IDatabase>().Open();
        using var query = connection.CreateCommand();
        query.CommandText = "SELECT SUM(length(CAST(delta AS BLOB))) FROM policy_history WHERE revision>$revision";
        query.Parameters.AddWithValue("$revision", initial);
        var bytes = Convert.ToInt64(query.ExecuteScalar());
        Assert.True(bytes > 0);
        Assert.Equal(requests, jira.Requests);
        _output.WriteLine($"Comparison p95 {samples.Order().ElementAt(94):F3} ms. History 101 deltas {bytes} bytes.");
    }

    [Fact]
    [Trait("Category", "Measurement")]
    public async Task CompareDirectAndGatewayReadsAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        await using var gateway = await GatewayTests.ClientAsync(host.Endpoint, token);
        await using var direct = await GatewayTests.ClientAsync(jira.Endpoint, jira.Key);
        const int WARMUP = 20;
        const int SAMPLES = 200;
        var baseline = new List<double>();
        var mediated = new List<double>();
        for (var pair = -WARMUP; pair < SAMPLES; pair++)
        {
            double directMs;
            double gatewayMs;
            if (pair % 2 == 0)
            {
                directMs = await MeasureAsync(direct, "read");
                gatewayMs = await MeasureAsync(gateway, "jira__read");
            }
            else
            {
                gatewayMs = await MeasureAsync(gateway, "jira__read");
                directMs = await MeasureAsync(direct, "read");
            }

            if (pair >= 0)
            {
                baseline.Add(directMs);
                mediated.Add(gatewayMs);
            }
        }

        var delta = mediated.Zip(baseline, (via, plain) => via - plain);
        _output.WriteLine($"Pairs {SAMPLES}, warmup {WARMUP}, p95 in ms");
        _output.WriteLine($"Direct {P95(baseline):F3}, gateway {P95(mediated):F3}, paired overhead {P95(delta):F3}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "Measurement")]
    public async Task MeasureOpenApiDispatchesAsync(bool write)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        await using var rest = builder.Build();
        var key = Guid.NewGuid().ToString("N");
        var effects = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        var requests = 0;
        var operation = write ? "transition" : "summary";
        rest.Run(async context =>
        {
            Interlocked.Increment(ref requests);
            Assert.Equal("Bearer " + key, context.Request.Headers.Authorization.ToString());
            Assert.Equal("/projects/CORE/" + operation, context.Request.Path);
            Assert.Equal(write ? "POST" : "GET", context.Request.Method);
            if (write)
            {
                var id = context.Request.Headers["Idempotency-Key"].ToString();
                Assert.True(Guid.TryParseExact(id, "N", out _));
                Assert.True(effects.TryAdd(id, true));
                await context.Request.Body.CopyToAsync(Stream.Null);
            }
            await context.Response.WriteAsJsonAsync(new { project = "CORE", status = "Done", openCount = 5 });
        });
        await rest.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = host.Accounts.Create(new("worker"));
        using var op = host.Client(host.OperatorToken);
        var fixture = write ? File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "transition.json")) : RestTests.Fixture;
        var input = new ImportRequest(fixture, "tracker", rest.Urls.Single(), operation, "project",
            write ? ["status"] : ["project", "openCount"], key, host.Admin.Read().Revision)
        { ConfirmWrite = write };
        using var import = await op.PostAsJsonAsync("/api/openapi", input);
        import.EnsureSuccessStatusCode();
        host.Admin.Allow(new("dev"), new(new("tracker"), new(operation)), write ? [new(new("status"), ["Done"])] : []);
        host.Admin.Assign(new(new("worker"), new("dev"), new("CORE")), true);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        var arguments = new Dictionary<string, object?> { ["project"] = "CORE" };
        if (write)
        {
            arguments.Add("status", "Done");
        }
        const int WARMUP = 5;
        const int SAMPLES = 50;
        var times = new List<double>();
        var tool = "tracker__" + operation;
        for (var index = -WARMUP; index < SAMPLES; index++)
        {
            if (write)
            {
                Assert.True((await client.CallToolAsync(tool, arguments)).IsError);
                var approval = Assert.Single(host.Reviews.Waiting(false));
                host.Reviews.Decide(approval.Id, true, new("Verified"));
            }
            var start = Stopwatch.GetTimestamp();
            var response = await client.CallToolAsync(tool, arguments);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Assert.NotEqual(true, response.IsError);
            if (index >= 0)
            {
                times.Add(elapsed);
            }
        }
        Assert.Equal(SAMPLES + WARMUP, requests);
        Assert.Equal(write ? requests : 0, effects.Count);
        _output.WriteLine($"OpenAPI {operation}, {SAMPLES} dispatches, warmup {WARMUP}, p95 {P95(times):F3} ms");
    }

    private static double P95(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1];
    }

    private static async Task<double> MeasureAsync(McpClient client, string tool)
    {
        var arguments = new Dictionary<string, object?> { ["project"] = "CORE" };
        var start = Stopwatch.GetTimestamp();
        var result = await client.CallToolAsync(tool, arguments);
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Assert.NotEqual(true, result.IsError);
        Assert.Single(result.Content);
        return elapsed;
    }

    private readonly ITestOutputHelper _output;
}
