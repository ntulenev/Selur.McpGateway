using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class HistoryTests
{
    [Fact]
    public async Task PaginatesAndRetainsUnresolvedOperationsAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        var log = host.Resolve<IAuditTrail>();
        var at = DateTimeOffset.UtcNow.AddDays(-10);
        var call = new CallRecord(at, new("reports"), new(new("jira"), new("read")), true,
            "Succeeded", TimeSpan.FromMilliseconds(8));
        for (var i = 0; i < 201; i++)
        {
            log.Append(call with { Correlation = Guid.NewGuid().ToString("N") });
        }
        var first = host.Audit.Search(null, "JIRA__READ");
        Assert.Equal(200, first.Length);
        Assert.Single(host.Audit.Search(first[^1].Sequence, "reports"));
        var metric = Assert.Single(host.Audit.Metrics());
        Assert.Equal(201, metric.Calls);
        Assert.Equal(8, metric.AverageMs);
        log.Append(call with { Outcome = "Outcome unknown" });
        log.Append(call with { Correlation = "pending", Outcome = "Pending" });
        Assert.Equal(201, log.Purge(at.AddDays(1)));
        Assert.Equal(2, host.Audit.History().Length);
        using var http = host.Client(host.OperatorToken);
        Assert.True((await http.GetAsync("/ready")).IsSuccessStatusCode);
        Assert.True((await http.GetAsync("/api/metrics")).IsSuccessStatusCode);
    }
}
