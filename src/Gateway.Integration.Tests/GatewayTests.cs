using System.Net;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class GatewayTests
{
    [Fact]
    public async Task DeniesMalformedArgumentsAndUnknownNamesWithoutRecordingInputAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        await using var client = await ClientAsync(host.Endpoint, token);
        var before = jira.Requests;
        var hidden = Guid.NewGuid().ToString("N");
        var unknown = await client.CallToolAsync(hidden, new Dictionary<string, object?> { ["project"] = "CORE" });
        Assert.True(unknown.IsError);
        var malformed = await client.CallToolAsync("jira__read",
            new Dictionary<string, object?> { ["project"] = new { key = "CORE" } });
        Assert.True(malformed.IsError);
        Assert.Equal(before, jira.Requests);
        var audit = host.Audit.History();
        Assert.Equal(2, audit.Length);
        Assert.Null(audit[1].Tool);
        Assert.All(audit, row => Assert.False(row.Allowed));
        host.AssertNotPersisted(hidden);
    }

    [Fact]
    public async Task DeniedCallsNeverContactEitherServiceAsync()
    {
        await using var jira = new SyntheticService("jira");
        await using var wiki = new SyntheticService("wiki");
        await jira.StartAsync();
        await wiki.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        foreach (var server in new[] { jira, wiki })
        {
            await host.Catalog.ConnectAsync(new(new(server.Name), new(server.Endpoint)), new(server.Key), default);
        }

        var reporting = new Assignment(new("reports"), new("reporting"), new("CORE"));
        var development = new Assignment(new("dev"), new("development"), new("CORE"));
        var url = host.Endpoint;
        using var anonymous = new HttpClient();
        using var unauthenticated = await anonymous.PostAsync(url, null);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        await using var reporter = await ClientAsync(url, host.Accounts.Create(reporting.Agent));
        await using var developer = await ClientAsync(url, host.Accounts.Create(development.Agent));
        host.Admin.Assign(reporting, true);
        host.Admin.Assign(development, true);
        Assert.Empty(await developer.ListToolsAsync());
        foreach (var read in host.Admin.Read().Tools.Where(t => t.Id.Name.Value == "read"))
        {
            host.Admin.Allow(reporting.Role, read.Id, []);
            host.Admin.Allow(development.Role, read.Id, []);
        }

        host.Admin.Allow(development.Role, new(new("jira"), new("transition")), [new(new("status"), ["Done"])]);
        Assert.Equal(["jira__read", "wiki__read"], (await reporter.ListToolsAsync()).Select(t => t.Name));
        Assert.Equal(["jira__read", "jira__transition", "wiki__read"],
            (await developer.ListToolsAsync()).Select(t => t.Name));
        Assert.Equal("wiki CORE Open", await ReadAsync(reporter, "wiki"));
        Assert.Equal("jira CORE Open", await ReadAsync(reporter, "jira"));

        var before = (jira.Requests, wiki.Requests);
        Assert.True((await ChangeAsync(reporter)).IsError);
        Assert.True((await ChangeAsync(developer, "OTHER")).IsError);
        Assert.True((await ChangeAsync(developer, status: "Closed")).IsError);
        Assert.Equal(before, (jira.Requests, wiki.Requests));
        Assert.Equal("Open", jira.Status);
        Assert.False((await ChangeAsync(developer)).IsError);
        Assert.Equal("Done", jira.Status);
        host.Admin.Assign(development, false);
        before = (jira.Requests, wiki.Requests);
        Assert.True((await ChangeAsync(developer)).IsError);
        Assert.Empty(await developer.ListToolsAsync());
        Assert.Equal(before, (jira.Requests, wiki.Requests));
        Assert.Equal(4, host.Audit.History().Count(e => !e.Allowed));
        Assert.Equal("Denied", host.Audit.History()[0].Outcome);
    }

    [Fact]
    public async Task SuspendRotateRestartAndResumeAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var id = new AgentId("reports");
        await using var client = await ClientAsync(host.Endpoint, token);
        var before = jira.Requests;
        host.Accounts.Suspend(id, true);
        await Assert.ThrowsAnyAsync<Exception>(() => ReadAsync(client, "jira"));
        Assert.Equal(before, jira.Requests);
        var next = host.Accounts.Rotate(id);
        await host.RestartAsync();
        Assert.Contains(id, host.Admin.Read().Suspended);
        using var suspended = host.Client(next);
        Assert.Equal(HttpStatusCode.Unauthorized, (await suspended.PostAsync("/mcp", null)).StatusCode);
        host.Accounts.Suspend(id, false);
        using var old = host.Client(token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.PostAsync("/mcp", null)).StatusCode);
        await using var connected = await ClientAsync(host.Endpoint, next);
        Assert.Equal("jira CORE Open", await ReadAsync(connected, "jira"));
    }

    internal static Task<McpClient> ClientAsync(Uri url, string token) =>
        McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = url,
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + token },
            EnableStandaloneGetStream = false
        }));

    private static ValueTask<CallToolResult> ChangeAsync(McpClient client, string project = "CORE", string status = "Done") =>
        client.CallToolAsync("jira__transition",
            new Dictionary<string, object?> { ["project"] = project, ["status"] = status });

    internal static async Task<string> ReadAsync(McpClient client, string source)
    {
        var result = await client.CallToolAsync(source + "__read", new Dictionary<string, object?> { ["project"] = "CORE" });
        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }
}
