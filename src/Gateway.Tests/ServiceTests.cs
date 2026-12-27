using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class ServiceTests
{
    [Fact]
    public async Task SuspendsComparesAndRemovesOneSourceWithoutInterruptingTheOtherAsync()
    {
        await using var jira = new SyntheticService("jira");
        await using var wiki = new SyntheticService("wiki");
        await jira.StartAsync();
        await wiki.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var admin = host.Admin;
        var source = new SourceId("jira");
        await admin.ConnectAsync(new(new("wiki"), new(wiki.Endpoint)), new(wiki.Key), default);
        admin.Allow(new("reporting"), new(new("wiki"), new("read")), []);
        await using var agent = await GatewayTests.ClientAsync(host.Endpoint, token);
        admin.Disable(source, true);
        var before = jira.Requests;
        Assert.Equal("Access denied.", await GatewayTests.ReadAsync(agent, "jira"));
        Assert.Equal(before, jira.Requests);
        Assert.Equal("wiki__read", Assert.Single(await agent.ListToolsAsync()).Name);
        Assert.Equal("wiki CORE Open", await GatewayTests.ReadAsync(agent, "wiki"));
        admin.Disable(source, false);
        jira.Revision = "Revised";
        var diff = Assert.Single(await admin.CompareAsync(source, default));
        Assert.Equal("reporting", Assert.Single(diff.Roles));
        Assert.Equal(2, admin.Read().Grants.Length);
        await admin.RefreshAsync(source, null, default);
        Assert.Single(admin.Read().Grants);
        Assert.NotNull(admin.Read().Services.Single(s => s.Id == source).Discovered);
        admin.Disconnect(source);
        Assert.Single(admin.Read().Services);
        Assert.Single(admin.Read().Tools);
    }
}
