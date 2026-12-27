using System.Diagnostics;

using ModelContextProtocol.Client;

using Xunit.Abstractions;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class LatencyTests
{
    public LatencyTests(ITestOutputHelper output)
    {
        _output = output;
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
