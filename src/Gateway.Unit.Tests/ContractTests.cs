using System.Text.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class ContractTests
{
    [Fact]
    public void OperatorReportsPreserveNamesNullsAndNestedValues()
    {
        var epoch = DateTimeOffset.UnixEpoch;
        var report = new AccessReport(6, epoch, epoch.AddDays(1), epoch, false,
            [new("Grant", new("2b28bd7a849a4d158b119e70477bc3c4"),
                "reader/wiki__read", null, true, new(0, null))]);
        Snapshot(AccessReportResponse.Map(report), """
            {
              "revision": 6,
              "from": "1970-01-01T00:00:00+00:00",
              "through": "1970-01-02T00:00:00+00:00",
              "coverageSince": "1970-01-01T00:00:00+00:00",
              "hasUnattributed": false,
              "entries": [{
                "kind": "Grant", "version": "2b28bd7a849a4d158b119e70477bc3c4", "target": "reader/wiki__read",
                "expires": null, "effective": true, "usage": {"count": 0, "lastUsed": null}
              }],
              "complete": true
            }
            """);

        var metric = new ServiceMetric("wiki", 3, 1, 25.5);
        Snapshot(ServiceMetricResponse.From(metric), """
            {"source": "wiki", "calls": 3, "failures": 1, "averageMs": 25.5}
            """);

        var directory = AdminMapper.Directory(new([], [], [], [], [])
        {
            AsOf = DateTimeOffset.UnixEpoch,
            Budgets = [new("bot", 8, 3)],
            Capacity = [new("wiki", 10, 0)]
        });
        Snapshot(directory, """
            {
              "agents": [], "services": [], "tools": [], "assignments": [], "grants": [],
              "suspended": [], "revision": 0, "asOf": "1970-01-01T00:00:00+00:00",
              "budgets": [{"name": "bot", "limit": 8, "used": 3}],
              "capacity": [{"name": "wiki", "limit": 10, "used": 0}]
            }
            """);
    }

    [Fact]
    public void PolicyPointsKeepStringIdentifiersAndNestedNames()
    {
        var edit = new PolicyEdit(new(new("bot"), new("reader"), new("APP")),
            null, null, [], null, true);
        const string registration = "0123456789abcdef0123456789abcdef";
        const string version = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var snapshot = new PolicyPoint(edit, new(registration), new(version), 8, null);
        var point = JsonSerializer.SerializeToElement(
            PolicyPointResponse.From(snapshot), JsonSerializerOptions.Web);

        Assert.Equal(registration, point.GetProperty("registration").GetString());
        Assert.Equal(version, point.GetProperty("version").GetString());
        Assert.Equal(JsonValueKind.Null, point.GetProperty("controls").ValueKind);
        var member = point.GetProperty("edit").GetProperty("assignment");
        Assert.Equal("bot", member.GetProperty("agent").GetProperty("value").GetString());
        Assert.Throws<ArgumentException>(() => new RegistrationId(" "));
        Assert.Throws<ArgumentException>(() => new PermissionVersion("invalid"));
        Assert.Throws<ArgumentException>(() => new ControlVersion(version + " "));
    }

    private static void Snapshot<T>(T value, string expected)
    {
        var actual = JsonSerializer.SerializeToElement(value, JsonSerializerOptions.Web);
        Assert.True(JsonElement.DeepEquals(JsonElement.Parse(expected), actual),
            actual.GetRawText());
    }
}
