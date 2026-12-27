using Selur.McpGateway.Models.Access;

using Xunit.Abstractions;

namespace Selur.McpGateway.Gateway.Tests;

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
        var admin = host.Admin;
        admin.Review(new(source, new("read")), true);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        var revision = admin.Read().Revision;
        Assert.False(await admin.CheckNextAsync(default));
        Assert.Throws<ArgumentException>(() => admin.Schedule(source, 1));
        admin.Schedule(source, 5);
        var start = System.Diagnostics.Stopwatch.StartNew();
        var before = jira.Discoveries;
        jira.Revision = "New";
        for (var index = 0; index < 10; index++)
        {
            Assert.True(await admin.CheckNextAsync(default));
            Assert.False(await admin.CheckNextAsync(default));
            Assert.Single(admin.Monitor(source).Changes);
            if (index == 0) Assert.Single(admin.Waiting(false));
            clock.Now = clock.Now.AddMinutes(5);
        }
        output.WriteLine($"Discovery 10 scans in {start.Elapsed.TotalMilliseconds:F2} ms");
        Assert.Equal(before + 10, jira.Discoveries);
        Assert.Equal(revision, admin.Read().Revision);
        Assert.Single(admin.Read().Grants);
        var status = admin.Monitor(source);
        var key = jira.Key;
        jira.Key = "unavailable";
        Assert.True(await admin.CheckNextAsync(default));
        var failed = admin.Monitor(source);
        Assert.True(failed.Failed);
        Assert.Equal(status.Succeeded, failed.Succeeded);
        Assert.True(failed.Attempted > failed.Succeeded);
        Assert.Single(failed.Changes);
        Assert.False(await admin.CheckNextAsync(default));
        jira.Key = key;
        admin.Disable(source, true);
        clock.Now = clock.Now.AddMinutes(5);
        Assert.False(await admin.CheckNextAsync(default));
        admin.Disable(source, false);
        await host.RestartAsync();
        Assert.True(await host.Admin.CheckNextAsync(default));
        Assert.False(host.Admin.Monitor(source).Failed);
        host.Admin.Schedule(source, 0);
        Assert.False(await host.Admin.CheckNextAsync(default));
        Assert.Equal(0, jira.Invocations);
    }
}
