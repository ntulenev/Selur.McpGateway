using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Integration.Tests;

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
        var source = new SourceId("jira");
        await host.Catalog.ConnectAsync(new(new("wiki"), new(wiki.Endpoint)), new(wiki.Key), default);
        host.Admin.Allow(new("reporting"), new(new("wiki"), new("read")), []);
        await using var agent = await GatewayTests.ClientAsync(host.Endpoint, token);
        host.Catalog.Disable(source, true);
        var before = jira.Requests;
        Assert.Equal("Access denied.", await GatewayTests.ReadAsync(agent, "jira"));
        Assert.Equal(before, jira.Requests);
        Assert.Equal("wiki__read", Assert.Single(await agent.ListToolsAsync()).Name);
        Assert.Equal("wiki CORE Open", await GatewayTests.ReadAsync(agent, "wiki"));
        host.Catalog.Disable(source, false);
        jira.Revision = "Revised";
        var diff = Assert.Single(await host.Catalog.CompareAsync(source, default));
        Assert.Equal("reporting", Assert.Single(diff.Roles));
        Assert.Equal(2, host.Admin.Read().Grants.Length);
        await host.Catalog.RefreshAsync(source, null, default);
        Assert.Single(host.Admin.Read().Grants);
        Assert.NotNull(host.Admin.Read().Services.Single(s => s.Id == source).Discovered);
        host.Catalog.Disconnect(source);
        Assert.Single(host.Admin.Read().Services);
        Assert.Single(host.Admin.Read().Tools);
    }
}
