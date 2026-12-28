using Selur.McpGateway.Models.Access;

using Xunit.Abstractions;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class MonitorTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Measurement")]
    public async Task RecordsDriftWithoutDispatchOrChangesToPolicyAsync()
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var source = new SourceId("jira");
        host.Admin.Review(new(source, new("read")), true);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        var revision = host.Admin.Read().Revision;
        Assert.False(await host.Catalog.CheckNextAsync(default));
        Assert.Throws<ArgumentException>(() => host.Catalog.Schedule(source, 1));
        host.Catalog.Schedule(source, 5);
        var start = System.Diagnostics.Stopwatch.StartNew();
        var before = jira.Discoveries;
        jira.Revision = "New";
        for (var index = 0; index < 10; index++)
        {
            Assert.True(await host.Catalog.CheckNextAsync(default));
            Assert.False(await host.Catalog.CheckNextAsync(default));
            Assert.Single(host.Catalog.Monitor(source).Changes);
            if (index == 0)
                Assert.Single(host.Reviews.Waiting(false));
            clock.Now = clock.Now.AddMinutes(5);
        }
        output.WriteLine($"Discovery 10 scans in {start.Elapsed.TotalMilliseconds:F2} ms");
        Assert.Equal(before + 10, jira.Discoveries);
        Assert.Equal(revision, host.Admin.Read().Revision);
        Assert.Single(host.Admin.Read().Grants);
        var status = host.Catalog.Monitor(source);
        var key = jira.Key;
        jira.Key = "unavailable";
        Assert.True(await host.Catalog.CheckNextAsync(default));
        var failed = host.Catalog.Monitor(source);
        Assert.True(failed.Failed);
        Assert.Equal(status.Succeeded, failed.Succeeded);
        Assert.True(failed.Attempted > failed.Succeeded);
        Assert.Single(failed.Changes);
        Assert.False(await host.Catalog.CheckNextAsync(default));
        jira.Key = key;
        host.Catalog.Disable(source, true);
        clock.Now = clock.Now.AddMinutes(5);
        Assert.False(await host.Catalog.CheckNextAsync(default));
        host.Catalog.Disable(source, false);
        await host.RestartAsync();
        Assert.True(await host.Catalog.CheckNextAsync(default));
        Assert.False(host.Catalog.Monitor(source).Failed);
        host.Catalog.Schedule(source, 0);
        Assert.False(await host.Catalog.CheckNextAsync(default));
        Assert.Equal(0, jira.Invocations);
    }

    [Fact]
    public async Task RechecksRemoteDefinitionLocalRevisionAndAffectedCasesAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        var source = new SourceId("jira");
        var transition = new ToolId(source, new("transition"));
        host.Admin.Allow(new("reporting"), transition, [new(new("status"), ["Done"])]);
        host.Admin.SaveSuite(new("scope", 0, true, [new(new("reports"), new(source, new("read")),
            [new(new("project"), "CORE", TypeCode.String)], "Allow")]));
        jira.Revision = "First";
        var first = await host.Catalog.ReviewCatalogAsync(source, null, default);
        Assert.Equal("reporting", Assert.Single(Assert.Single(first.Changes).Roles));
        Assert.Contains("scope v1", Assert.Single(first.Examples));
        jira.Revision = "Second";
        await Assert.ThrowsAsync<ConflictException>(() => host.Catalog.ReviewCatalogAsync(source, first.Confirmation, default));
        var second = await host.Catalog.ReviewCatalogAsync(source, null, default);
        host.Accounts.Budget(new("reports"), 8);
        await Assert.ThrowsAsync<ConflictException>(() => host.Catalog.ReviewCatalogAsync(source, second.Confirmation, default));
        var current = await host.Catalog.ReviewCatalogAsync(source, null, default);
        Assert.Equal(2, host.Admin.Read().Grants.Length);
        await host.Catalog.ReviewCatalogAsync(source, current.Confirmation, default);
        Assert.Equal(transition, Assert.Single(host.Admin.Read().Grants).Tool.Id);
        Assert.Equal(0, jira.Invocations);
    }

    [Fact]
    public async Task ScheduleChecksOnlyTheDirectoryAndTheObservedIntervalAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = new TestClock() };
        await host.StartAsync();
        await host.RegisterAsync(jira);
        var source = new SourceId("jira");
        var revision = host.Admin.Read().Revision;
        host.Catalog.Schedule(source, 5, revision, 0);
        Assert.Throws<ConflictException>(() => host.Catalog.Schedule(source, 0, revision, 0));
        Assert.Equal(5, host.Catalog.Monitor(source).Minutes);
        Assert.True(await host.Catalog.CheckNextAsync(default));
        host.Catalog.Schedule(source, 5, revision, 5);
        Assert.False(await host.Catalog.CheckNextAsync(default));
        host.Catalog.Schedule(source, 10, revision, 5);
        Assert.Equal(10, host.Catalog.Monitor(source).Minutes);
        Assert.Equal(revision, host.Admin.Read().Revision);
        await host.RestartAsync();
        Assert.Throws<ConflictException>(() => host.Catalog.Schedule(source, 30, revision, 5));
        Assert.Throws<ConflictException>(() => host.Catalog.Schedule(source, 10, revision - 1, 10));
        Assert.Throws<ConflictException>(() => host.Catalog.Schedule(new("missing"), 0, revision, 0));
        host.Catalog.Schedule(source, 0, revision, 10);
        Assert.Equal(0, host.Catalog.Monitor(source).Minutes);
        Assert.Equal(revision, host.Admin.Read().Revision);
    }
}
