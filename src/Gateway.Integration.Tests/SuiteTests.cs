using System.Net;
using System.Net.Http.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class SuiteTests
{
    [Fact]
    public async Task PersistsBoundedSyntheticExamplesAndRejectsStaleVersionsAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        using var admin = host.Client(host.OperatorToken);
        using var reader = host.Client(host.Accounts.Issue(new(new("viewer"), "ReadOnly")));
        var samples = new[] { new { agent = "reports", tool = "jira__read",
            arguments = new { project = "CORE", priority = 1, urgent = true }, expected = "Deny" } };
        var body = new { name = "test", version = 0, required = false, cases = samples };
        const string url = "/api/suites";
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(url, body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(url, body with
        { cases = Enumerable.Repeat(samples[0], 33).ToArray() })).StatusCode);
        Assert.True((await admin.PostAsJsonAsync(url, body)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(url, body)).StatusCode);
        await host.RestartAsync();
        using var next = host.Client(host.OperatorToken);
        var saved = Assert.Single((await next.GetFromJsonAsync<SuiteRequest[]>(url))!);
        Assert.Equal(1, saved.Version);
        Assert.True(saved.Cases[0].Arguments.GetProperty("urgent").GetBoolean());
        Assert.Equal(1, saved.Cases[0].Arguments.GetProperty("priority").GetInt32());
        Assert.True((await next.PostAsJsonAsync(url, saved with { Required = true })).IsSuccessStatusCode);
        Assert.Equal(2, host.Admin.Suites().Single().Version);
    }

    [Fact]
    public async Task RequiredChecksProtectBothDirectionsAndRejectConcurrentChangesAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var revision = host.Admin.Read().Revision;
        var editor = host.Resolve<IPolicyEditor>();
        var requests = jira.Requests;
        var grant = new ToolId(new("jira"), new("read"));
        PolicyCase Example(string project, string expected)
        {
            return new(new("reports"), grant,
            [new(new("project"), project, TypeCode.String)], expected);
        }

        var saved = host.Admin.SaveSuite(new("scope", 0, true, [Example("CORE", "Allow"), Example("OTHER", "Deny")]));
        PolicyEdit Assign(string project)
        {
            return new(new(new("reports"), new("reporting"), new(project)), null, null, [], null, true);
        }

        var bad = editor.Stage(revision, [Assign("OTHER")]);
        Assert.False(Assert.Single(bad.Checks).Passed);
        Assert.Throws<ConflictException>(() => editor.Publish(bad.Id));
        Assert.Equal(revision, host.Admin.Read().Revision);
        var stale = editor.Stage(revision, [Assign("APP")]);
        var updated = host.Admin.SaveSuite(saved with { Cases = [.. saved.Cases, Example("APP", "Allow")] });
        Assert.Throws<ConflictException>(() => editor.Publish(stale.Id));
        var good = editor.Stage(revision, [Assign("APP")]);
        Assert.True(Assert.Single(good.Checks).Passed);
        editor.Publish(good.Id);
        Assert.Contains("scope v2 pass", host.Audit.Changes()[0].Target);
        var reverse = editor.Reverse(good.Id);
        Assert.False(Assert.Single(reverse.Checks).Passed);
        Assert.Throws<ConflictException>(() => editor.Publish(reverse.Id));
        Assert.Equal(requests, jira.Requests);
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
        host.Admin.SaveSuite(updated with { Required = false });
        var advisory = editor.Reverse(good.Id);
        editor.Publish(advisory.Id);
        Assert.Contains("scope v3 fail", host.Audit.Changes()[0].Target);
    }

    [Theory]
    [InlineData("\"required\":false", "\"required\":true,\"required\":false")]
    [InlineData("\"expected\":\"Allow\"", "\"expected\":\"Deny\",\"expected\":\"Allow\"")]
    [InlineData("\"project\":\"CORE\"", "\"project\":\"OPS\",\"project\":\"CORE\"")]
    public async Task RepeatedFieldsCannotReplaceASavedSuiteAsync(string field, string repeated)
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        using var admin = host.Client(host.OperatorToken);
        const string url = "/api/suites";
        const string json = """
            {"name":"scope","version":0,"required":false,"cases":[{"agent":"reports",
            "tool":"jira__read","arguments":{"project":"CORE","units":1.0000000000000001},
            "expected":"Allow"}]}
            """;
        using var original = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var reply = await admin.PostAsync(url, original);
        reply.EnsureSuccessStatusCode();
        var before = await admin.GetStringAsync(url);
        Assert.Contains("1.0000000000000001", before);
        var invalid = json.Replace("\"version\":0", "\"version\":1").Replace(field, repeated);
        using var content = new StringContent(invalid, System.Text.Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(url, content)).StatusCode);
        Assert.Equal(before, await admin.GetStringAsync(url));
    }

    [Theory]
    [InlineData("\"required\":true,")]
    [InlineData("\"arguments\":{},")]
    [InlineData("\"version\":1,")]
    public async Task IncompleteUpdatesKeepTheRequiredSuiteAsync(string omitted)
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        using var admin = host.Client(host.OperatorToken);
        const string url = "/api/suites";
        const string update = """
            {"name":"scope","version":1,"required":true,"cases":[{"agent":"reports",
            "tool":"jira__read","arguments":{},"expected":"Allow"}]}
            """;
        using var create = new StringContent(update.Replace("\"version\":1", "\"version\":0"),
            System.Text.Encoding.UTF8, "application/json");
        using var saved = await admin.PostAsync(url, create);
        saved.EnsureSuccessStatusCode();
        var before = await admin.GetStringAsync(url);
        using var incomplete = new StringContent(update.Replace(omitted, ""),
            System.Text.Encoding.UTF8, "application/json");
        using var reply = await admin.PostAsync(url, incomplete);
        Assert.Equal(HttpStatusCode.BadRequest, reply.StatusCode);
        Assert.Equal(before, await admin.GetStringAsync(url));
        Assert.True(Assert.Single(host.Admin.Suites()).Required);
    }
}
