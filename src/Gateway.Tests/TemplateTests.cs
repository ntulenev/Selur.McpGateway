using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class TemplateTests
{
    [Fact]
    public async Task ExportsOnlySelectedMcpGrantsWithNoConnectionOrAssignmentAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        using var reader = host.Client(host.Accounts.Issue(new(new("reader"), "ReadOnly")));
        var requests = jira.Requests;
        var revision = host.Admin.Read().Revision;
        const string url = "/api/role-templates/export";
        var selection = new { role = "reporting", tools = new[] { "jira__read" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(url, selection)).StatusCode);
        var response = await admin.PostAsJsonAsync(url, selection);
        var json = await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        foreach (var secret in new[] { jira.Key, jira.Endpoint.Host, "reports", "CORE", "Original", "transition" })
            Assert.DoesNotContain(secret, json);
        var template = (await response.Content.ReadFromJsonAsync<RoleTemplateResponse>())!;
        Assert.Equal(1, template.Version);
        Assert.Equal("9818CF3CA67759A00414E4D8F25F58E7744B4BE10B34E3F422698D5A8040B9AB", Assert.Single(template.Grants).SchemaSha256);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(url,
            selection with { tools = ["jira__read", "jira__read"] })).StatusCode);
        Assert.Equal(revision, host.Admin.Read().Revision);
        Assert.Equal(requests, jira.Requests);
    }

    [Fact]
    public async Task MapsAcrossInstallationsAndPublishesOnlyOnceAfterIndependentReviewAsync()
    {
        await using var jira = new SyntheticService("jira");
        await using var local = new SyntheticService("issues") { Revision = "Incompatible" };
        await jira.StartAsync();
        await local.StartAsync();
        await using var source = new GatewayHost();
        await using var host = new GatewayHost();
        await source.StartAsync();
        await host.StartAsync();
        await source.RegisterAsync(jira);
        var original = RoleTemplateResponse.From(
            source.Resolve<IPolicyEditor>().Export(new("reporting"), ["jira__read"]));
        await host.Catalog.ConnectAsync(new(new("issues"), new(local.Endpoint)), new(local.Key), default);
        host.Accounts.Create(new("local"));
        host.Accounts.Create(new("isolated"));
        host.Admin.Assign(new(new("local"), new("reports"), new("APP")), true);
        using var author = host.Client(host.Accounts.Issue(new(new("author"), "Administrator")));
        using var peer = host.Client(host.Accounts.Issue(new(new("peer"), "Administrator")));
        const string url = "/api/role-templates/import";
        var data = new { template = original, role = "reports", sources = new[] { new SourceMapping("jira", "issues") }, selected = new[] { "jira__read" } };
        var count = local.Requests;
        var before = host.Admin.Read().Revision;
        var failure = await author.PostAsJsonAsync(url, data);
        Assert.Equal(HttpStatusCode.Conflict, failure.StatusCode);
        Assert.Contains("schema mismatch", await failure.Content.ReadAsStringAsync());
        Assert.Equal(before, host.Admin.Read().Revision);
        Assert.Equal(count, local.Requests);
        local.Revision = jira.Revision;
        await host.Catalog.RefreshAsync(new("issues"), null, default);
        count = local.Requests;
        var grant = original.Grants.Single();
        foreach (var invalid in new[] {
            original with { Version = 2 }, original with { Grants = [grant, grant] },
            original with { Grants = [grant with { Review = true }] },
            original with { Grants = [grant with { Projection = ["result"] }] },
            original with { Grants = [grant with { Expires = TestClock.UtcMilliseconds().AddHours(1).AddTicks(1) }] },
            original with { Grants = [grant with { Expires = DateTimeOffset.UtcNow.AddDays(-1) }] }
        })
            Assert.False((await author.PostAsJsonAsync(url, data with { template = invalid })).IsSuccessStatusCode);
        var state = host.Admin.Read();
        Assert.Empty(state.Grants);
        var response = await author.PostAsJsonAsync(url, data);
        var check = (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TemplatePreviewResponse>())!;
        Assert.Contains("local / APP", check.Members);
        var save = await author.PostAsJsonAsync("/api/proposals/save/" + check.Comparison!.Id, new { title = "Import" });
        var item = (await save.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ProposalResponse>())!;
        var path = "/api/proposals/" + item.Id;
        (await author.PostAsync(path + "/1/submit", null)).EnsureSuccessStatusCode();
        var result = await peer.PostAsync(path + "/2/review", null);
        var preview = (await result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PolicyPreviewResponse>())!;
        (await peer.PostAsync("/api/drafts/" + preview.Id + "/publish", null)).EnsureSuccessStatusCode();
        var version = Assert.Single(host.Admin.Read().Grants).Version;
        var retry = await author.PostAsJsonAsync(url, data);
        Assert.Null((await retry.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TemplatePreviewResponse>())!.Comparison);
        var current = host.Admin.Read();
        Assert.Equal(version, Assert.Single(current.Grants).Version);
        Assert.Equal("jira__read", current.Grants.Single().Origin);
        var baseline = host.Resolve<IPolicyEditor>().Pin("imported", new("reports"), current.Revision, 0);
        Assert.Equal("jira__read", Assert.Single(baseline.Entries).Point.Edit.Origin);
        Assert.Equal(state.Revision + 1, current.Revision);
        Assert.Single(current.Effective(new("local")));
        Assert.Empty(current.Effective(new("isolated")));
        Assert.Equal(count, local.Requests);
    }

    [Theory]
    [InlineData("\"values\":[\"Done\",null]", "")]
    [InlineData("\"values\":null", "")]
    [InlineData("\"values\":[null]", "")]
    [InlineData("\"values\":[],\"values\":[\"Done\"]", "")]
    [InlineData("\"other\":[]", "")]
    [InlineData("\"values\":[]", ",\"extra\":true")]
    [InlineData("\"values\":[]", ",\"version\":1")]
    public void StrictImportRejectsAmbiguousOrIncompleteFiles(string values, string extra)
    {
        var file = $$$"""
            {"version":1,"role":"source","grants":[{
              "tool":"jira__move","schemaSha256":"hash","review":true,
              "projection":[],"rules":[{"name":"status",{{{values}}}}],"expires":null
            }]{{{extra}}}}
            """;
        var request = new TemplateImport(JsonSerializer.Deserialize<JsonElement>(file),
            "target", [], []);
        Assert.Throws<ArgumentException>(() => request.Read());
    }
}
