using System.Net;
using System.Text;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class PreviewInputTests
{
    [Fact]
    public async Task RepeatedArgumentsAreRejectedByBothSimulationRoutesAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var op = host.Client(host.OperatorToken);
        var revision = host.Admin.Read().Revision;
        var requests = jira.Requests;
        var draft = host.Resolve<IPolicyEditor>().Stage(revision,
            [new(null, new(new("jira"), new("read")), null, [], null, true)]);
        foreach (var route in new[] { "/api/preview", $"/api/drafts/{draft.Id.Value}/test" })
        {
            foreach (var arguments in new[]
            {
                """{"project":"OTHER","project":"CORE"}""",
                """{"project":"CORE","project":"OTHER"}""",
                """{"project":"OTHER","\u0070roject":"CORE"}"""
            })
            {
                var sample = $$$"""{"agent":"reports","tool":"jira__read","arguments":{{{arguments}}}}""";
                using var body = new StringContent(sample, Encoding.UTF8, "application/json");
                using var result = await op.PostAsync(route, body);
                Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
            }
        }
        Assert.Equal(requests, jira.Requests);
        Assert.Equal(revision, host.Admin.Read().Revision);
    }
}
