using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class AuditTests
{
    [Fact]
    public async Task RecordsUncertainRemoteWriteWithoutRepeatingItAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        host.Admin.Allow(new("reporting"), new(new("jira"), new("transition")), [new(new("status"), ["Done"])]);
        using (var connection = host.Resolve<IDatabase>().Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                CREATE TRIGGER interrupt BEFORE UPDATE ON calls WHEN NEW.outcome='Succeeded'
                BEGIN SELECT RAISE(ABORT,'disk error'); END
                """;
            command.ExecuteNonQuery();
            await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
            var result = await client.CallToolAsync("jira__transition",
                new Dictionary<string, object?> { ["project"] = "CORE", ["status"] = "Done" });
            Assert.True(result.IsError);
        }
        Assert.Equal("Done", jira.Status);
        Assert.Equal("Pending", Assert.Single(host.Audit.History()).Outcome);
        var count = jira.Requests;
        await host.RestartAsync();
        Assert.Equal("Outcome unknown", Assert.Single(host.Audit.History()).Outcome);
        Assert.Equal(1, host.Reviews.Alerts().Unresolved);
        var id = Assert.Single(host.Audit.Search(null, null, true)).Correlation;
        var path = "/api/audit/" + id + "/findings";
        using var reader = host.Client(host.Accounts.Issue(new(new("reader"), "ReadOnly")));
        using var admin = host.Client(host.OperatorToken);
        var report = new { result = "Applied", evidence = "CASE-14" };
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(path, report)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(path, new { report.result, evidence = "private body" })).StatusCode);
        var invalid = new { result = "Complete", report.evidence };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(path, invalid)).StatusCode);
        Assert.Empty(host.Audit.Timeline(id).Findings);
        host.Audit.RecordFinding(id, new("Still unknown"), new("OPS-5"));
        Assert.Single(host.Audit.Search(null, null, true));
        var timeline = await admin.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/audit/" + id);
        var saved = timeline.GetProperty("findings")[0];
        Assert.Equal("Still unknown", saved.GetProperty("result").GetString());
        Assert.Equal("OPS-5", saved.GetProperty("evidence").GetString());
        host.Resolve<IAuditTrail>().Purge(DateTimeOffset.UtcNow.AddDays(1));
        Assert.Single(host.Audit.Search(null, null, true));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync(path, report)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(path, report)).StatusCode);
        await host.RestartAsync();
        Assert.Equal(0, host.Reviews.Alerts().Unresolved);
        Assert.Empty(host.Audit.Search(null, null, true));
        var trace = host.Audit.Timeline(id);
        Assert.Equal("Outcome unknown", trace.Outcome);
        Assert.Equal(new FindingOutcome("Applied"), trace.Findings[1].Result);
        Assert.Equal(new EvidenceReference("CASE-14"), trace.Findings[1].Evidence);
        Assert.Equal("@bootstrap", trace.Findings[1].Actor);
        Assert.Equal(count, jira.Requests);
    }

    [Fact]
    public async Task RecoversInterruptedDispatchAndStopsIfIntentCannotBeRecordedAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var before = jira.Requests;
        var pending = new CallRecord(DateTimeOffset.UtcNow, new("reports"), new(new("jira"), new("read")),
            true, "Pending", TimeSpan.Zero);
        host.Resolve<IAuditTrail>().Append(pending);
        await host.RestartAsync();
        var recovered = Assert.Single(host.Audit.History());
        Assert.Equal("Outcome unknown", recovered.Outcome);
        Assert.Equal(pending.Correlation, recovered.Correlation);
        using var connection = host.Resolve<IDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TRIGGER stop BEFORE INSERT ON calls BEGIN SELECT RAISE(ABORT,'disk error'); END";
        command.ExecuteNonQuery();
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        var result = await client.CallToolAsync("jira__read", new Dictionary<string, object?> { ["project"] = "CORE" });
        Assert.True(result.IsError);
        Assert.Equal(before, jira.Requests);
    }

    [Fact]
    public async Task OriginalDecisionSurvivesNewGrantsAndRestartAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var before = jira.Requests;
        var tool = new Models.Access.ToolId(new("jira"), new("transition"));
        host.Admin.Allow(new("reporting"), tool, [new(new("status"), ["Done"])]);
        var old = host.Admin.Read();
        await using (var client = await GatewayTests.ClientAsync(host.Endpoint, token))
        {
            var result = await client.CallToolAsync(tool.Qualified,
                new Dictionary<string, object?> { ["project"] = "CORE", ["status"] = "private-rejected-marker" });
            Assert.True(result.IsError);
        }
        var id = Assert.Single(host.Audit.History()).Correlation;
        Assert.Equal(before, jira.Requests);
        host.AssertNotPersisted("private-rejected-marker");
        host.Admin.Allow(new("reporting"), tool, [new(new("status"), [])]);
        await host.RestartAsync();
        var evidence = host.Audit.Timeline(id).Policy!;
        Assert.Equal("Value outside grant", evidence.Reason);
        Assert.Equal(old.Revision, evidence.Revision);
        Assert.Null(evidence.GrantVersion);
        Assert.NotEqual(old.Grants.Single(g => g.Tool.Id == tool).Version, host.Admin.Read().Grants.Single(g => g.Tool.Id == tool).Version);
        Assert.Equal(old.Assignments.Single().Version, host.Admin.Read().Assignments.Single().Version);
    }

    [Theory]
    [InlineData("Applied", true)]
    [InlineData("Not applied", true)]
    [InlineData("Still unknown", false)]
    public void OnlyDefinitiveFindingsResolveAnInvestigation(string value, bool resolves)
    {
        var result = new FindingOutcome(value);
        Assert.Equal(resolves, result.Resolves);
        Assert.Equal(value, result.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("applied")]
    [InlineData("Still unknown ")]
    [InlineData("Applied\n")]
    public void RejectsUnknownFindings(string? value)
    {
        Assert.Throws<ArgumentException>(() => new FindingOutcome(value!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("case-42")]
    [InlineData("OPS-14\n")]
    [InlineData("ABCDEFGHIJKLM-1")]
    [InlineData("OPS-1234567890123")]
    [InlineData("OPS-14 details")]
    public void EvidenceContainsOnlyABoundedCaseIdentifier(string? value)
    {
        Assert.Throws<ArgumentException>(() => new EvidenceReference(value!));
        Assert.Equal("ABCDEFGHIJKL-123456789012", new EvidenceReference("ABCDEFGHIJKL-123456789012").Value);
    }
}
