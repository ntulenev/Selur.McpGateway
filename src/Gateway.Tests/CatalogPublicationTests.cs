using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class CatalogPublicationTests
{
    [Fact]
    public async Task IdenticalImportsAndDiscoveriesPreserveReviewsAndDraftsAsync()
    {
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock };
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        var source = new SourceId("jira");
        host.Admin.Review(new(source, new("read")), true);
        using var admin = host.Client(host.OperatorToken);
        var document = JsonNode.Parse(RestTests.Fixture)!;
        var parameter = document["paths"]!["/projects/{project}/summary"]!["get"]!["parameters"]![0]!;
        parameter["schema"] = new JsonObject { ["type"] = "string", ["minLength"] = 1 };
        var request = new ImportRequest(document.ToJsonString(), "tracker", "http://127.0.0.1:58331",
            "summary", "project", ["project", "openCount"], Guid.NewGuid().ToString("N"), host.Admin.Read().Revision);
        (await admin.PostAsJsonAsync("/api/openapi", request)).EnsureSuccessStatusCode();
        await using var client = await GatewayTests.ClientAsync(host.Endpoint, token);
        Assert.Contains("Approval required", await GatewayTests.ReadAsync(client, "jira"));
        var approval = Assert.Single(host.Reviews.Waiting(false));
        var state = host.Admin.Read();
        var history = host.Audit.Changes().ToArray();
        var editor = host.Resolve<IPolicyEditor>();
        var draft = editor.Stage(state.Revision,
            [new(new(new("reports"), new("other"), new("OPS")), null, null, [], null, true)]);

        clock.Now = clock.Now.AddMinutes(1);
        parameter["schema"] = new JsonObject { ["minLength"] = 1, ["type"] = "string" };
        var same = request with
        {
            Document = document.ToJsonString(),
            Fields = ["openCount", "project"],
            Key = null,
            Revision = state.Revision
        };
        var preview = await admin.PostAsJsonAsync("/api/openapi/preview", same);
        Assert.Equal("Unchanged", (await preview.Content.ReadFromJsonAsync<CatalogChangeResponse>())!.Change);
        (await admin.PostAsJsonAsync("/api/openapi", same)).EnsureSuccessStatusCode();
        Assert.Equal(state.Revision, host.Admin.Read().Revision);
        Assert.Equal(approval.Id, Assert.Single(host.Reviews.Waiting(false)).Id);
        var review = await host.Catalog.ReviewCatalogAsync(source, null, default);
        Assert.Empty(review.Changes);
        jira.ReadSchema = Reordered(jira.Revision);
        Assert.Empty(await host.Catalog.CompareAsync(source, default));
        await host.Catalog.ReviewCatalogAsync(source, review.Confirmation, default);
        Assert.Equal(approval.Id, Assert.Single(host.Reviews.Waiting(false)).Id);
        Assert.Equal(clock.Now, host.Admin.Read().Services.Single(s => s.Id == source).Discovered);

        host.Reviews.Decide(approval.Id, true, new("Verified"));
        clock.Now = clock.Now.AddMinutes(1);
        await host.Catalog.RefreshAsync(source, null, default);
        var current = host.Admin.Read();
        Assert.Equal(clock.Now, current.Services.Single(s => s.Id == source).Discovered);
        var original = state.Services.Single(s => s.Id != source);
        var retained = current.Services.Single(s => s.Id == original.Id);
        Assert.Equal(original.Discovered, retained.Discovered);
        Assert.Equal(original.BindingId, retained.BindingId);
        Assert.True(original.Binding!.Matches(retained.Binding!));
        Assert.Equal(state.Revision, current.Revision);
        Assert.Equal(Assert.Single(state.Grants).Version, Assert.Single(current.Grants).Version);
        Assert.Equal("Approved", Assert.Single(host.Reviews.Approvals()).Status);
        Assert.Equal(history, host.Audit.Changes().ToArray());
        editor.Publish(draft.Id);
        parameter["schema"]!["minLength"] = 2;
        var changed = same with { Document = document.ToJsonString(), Revision = host.Admin.Read().Revision };
        (await admin.PostAsJsonAsync("/api/openapi", changed)).EnsureSuccessStatusCode();
        Assert.Equal(changed.Revision + 1, host.Admin.Read().Revision);
    }

    [Fact]
    public async Task NoChangeStillChecksVersionsAndExplicitRotationIsAuditedAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        var original = Assert.Single(host.Admin.Read().Services);
        var store = host.Resolve<ICatalogStore>();
        host.Admin.SaveSuite(new("scope", 0, false, []));
        Assert.Throws<ConflictException>(() => store.ConfirmUnchanged(original, []));
        var revision = host.Admin.Read().Revision;
        var count = host.Audit.Changes().Length;
        var previous = Assert.Single(host.Admin.Read().Grants);
        jira.ReadSchema = Reordered(jira.Revision);
        jira.Key = Guid.NewGuid().ToString("N");
        await host.Catalog.RefreshAsync(original.Id, new(jira.Key), default, revision);
        Assert.Equal(revision + 1, host.Admin.Read().Revision);
        Assert.Equal(count + 1, host.Audit.Changes().Length);
        var retained = Assert.Single(host.Admin.Read().Grants);
        Assert.Equal(previous.Version, retained.Version);
        Assert.Equal(previous.Tool.Schema, retained.Tool.Schema);
        Assert.Throws<ConflictException>(() => store.ConfirmUnchanged(original));
        await host.Catalog.RefreshAsync(original.Id, null, default);
        Assert.Equal(revision + 1, host.Admin.Read().Revision);
    }

    [Fact]
    public void ComparisonPreservesArraysConstraintsAndAmbiguousObjects()
    {
        Assert.True(SchemaComparison.Equivalent("""{"a":[{"x":1,"y":2}]}""", """{"a":[{"y":2,"x":1}]}"""));
        Assert.False(SchemaComparison.Equivalent("""{"enum":[1,2]}""", """{"enum":[2,1]}"""));
        Assert.False(SchemaComparison.Equivalent("""{"minimum":1}""", """{"minimum":2}"""));
        Assert.False(SchemaComparison.Equivalent("""{"x":1,"x":2}""", """{"x":2,"x":1}"""));
    }

    private static JsonElement Reordered(string description) => JsonSerializer.SerializeToElement(new
    {
        required = new[] { "project" },
        properties = new { project = new { description, type = "string" } },
        type = "object"
    });
}
