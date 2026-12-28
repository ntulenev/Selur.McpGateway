using System.Net.Http.Json;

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
        var request = new ImportRequest(RestTests.Fixture, "tracker", "http://127.0.0.1:58331",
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
        var same = request with { Fields = ["openCount", "project"], Key = null, Revision = state.Revision };
        (await admin.PostAsJsonAsync("/api/openapi", same)).EnsureSuccessStatusCode();
        Assert.Equal(state.Revision, host.Admin.Read().Revision);
        Assert.Equal(approval.Id, Assert.Single(host.Reviews.Waiting(false)).Id);
        var review = await host.Catalog.ReviewCatalogAsync(source, null, default);
        Assert.Empty(review.Changes);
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
        jira.Key = Guid.NewGuid().ToString("N");
        await host.Catalog.RefreshAsync(original.Id, new(jira.Key), default, revision);
        Assert.Equal(revision + 1, host.Admin.Read().Revision);
        Assert.Equal(count + 1, host.Audit.Changes().Length);
        Assert.Throws<ConflictException>(() => store.ConfirmUnchanged(original));
        await host.Catalog.RefreshAsync(original.Id, null, default);
        Assert.Equal(revision + 1, host.Admin.Read().Revision);
    }
}
