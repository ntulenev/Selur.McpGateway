using System.Collections.Immutable;
using System.Text.Json;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Moq;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Security;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class AdminRouteTests : IClassFixture<AdminRoutes>, IDisposable
{
    public AdminRouteTests(AdminRoutes routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        _routes = routes;
        _scope = routes.CreateScope();
    }

    public void Dispose() => _scope.Dispose();

    [Fact]
    public async Task ReadinessReflectsRegistryAvailabilityAsync()
    {
        var admin = Port<IAdministration>();
        admin.SetupSequence(a => a.Read()).Returns(_case.State)
            .Throws(new InvalidOperationException("storage unavailable"));
        await SendAsync("GET", "/ready");
        await SendAsync("GET", "/ready", status: 503);
    }

    [Theory]
    [InlineData("GET", "/api/state", null)]
    [InlineData("POST", "/api/preview", null)]
    [InlineData("POST", "/api/approvals/{id:guid}", OperatorAccount.REVIEW)]
    [InlineData("POST", "/api/grant", OperatorAccount.ADMIN)]
    [InlineData("POST", "/api/services", OperatorAccount.ADMIN)]
    [InlineData("DELETE", "/api/operators/{name}", OperatorAccount.ADMIN)]
    public void RoutesCarryTheExpectedOperatorPolicies(string method, string route, string? policy)
    {
        var metadata = _routes.Find(method, route).Metadata;
        var policies = metadata.GetOrderedMetadata<IAuthorizeData>()
            .Select(item => item.Policy).ToArray();
        Assert.Equal(policy == null ? [GatewayAuthentication.OPERATOR] :
            new[] { GatewayAuthentication.OPERATOR, policy }, policies);
    }

    [Fact]
    public async Task PreviewExplainsASelectionWithoutApplyingChangesAsync()
    {
        var admin = Port<IAdministration>();
        admin.Setup(a => a.Read()).Returns(_case.State);
        foreach (var status in new[] { "Open", "Closed" })
        {
            var result = await SendAsync("POST", "/api/preview",
                new { agent = "bot", tool = _case.Name, arguments = new { status } });
            Assert.Equal(status == "Open", result.GetProperty("allowed").GetBoolean());
            Assert.Equal(status == "Open" ? "reader" : null, result.GetProperty("role").GetString());
            Assert.Equal(7, result.GetProperty("revision").GetInt64());
        }
        admin.Verify(a => a.Read(), Times.Exactly(2));
        admin.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DirectEditsRetainTheVersionAndReviewProjectionIntentAsync()
    {
        var admin = Port<IAdministration>();
        var condition = new PolicyCondition(7, false);
        var member = new { agent = "bot", project = "global", role = "reader", condition };
        var grant = new
        {
            role = "reader",
            source = "jira",
            tool = "move",
            condition,
            rules = new[] { new { name = "status", values = new[] { "Open" } } }
        };
        await PostAsync("/assign", member);
        await PostAsync("/revoke", member);
        await PostAsync("/grant", grant);
        await PostAsync("/deny", grant);
        await PostAsync("/review", new
        {
            source = "jira",
            tool = "move",
            review = true,
            projection = new[] { "title", "title" },
            condition
        });
        await PostAsync("/review", new { source = "jira", tool = "move", review = false });
        var assignment = _case.Member with { Version = null };
        admin.Verify(a => a.Assign(assignment, true, condition));
        admin.Verify(a => a.Assign(assignment, false, condition));
        admin.Verify(a => a.Allow(_case.Role, _case.Tool.Id,
            It.Is<ImmutableArray<ParameterRule>>(r => r.Single().Values.Single() == "Open"),
            null, condition));
        admin.Verify(a => a.Deny(_case.Role, _case.Tool.Id, condition));
        admin.Verify(a => a.Review(_case.Tool.Id, true,
            It.Is<ImmutableArray<ParameterName>>(p => p.Single().Value == "title"), condition));
        admin.Verify(a => a.Review(_case.Tool.Id, false,
            It.Is<ImmutableArray<ParameterName>>(p => p.IsDefault), null));
        admin.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task TokenRoutesExposeOnlyOneIssuedValueAndMatchObservedIdentitiesAsync()
    {
        var accounts = Port<IAccountAdministration>();
        var id = new CredentialId(Guid.NewGuid());
        var registration = new RegistrationId(new string('4', 32));
        var alice = new OperatorAccount(new("alice"), OperatorAccount.REVIEW);
        accounts.Setup(a => a.Operators()).Returns([alice with { Registration = registration.Value }]);
        accounts.Setup(a => a.Issue(alice)).Returns("operator-token");
        accounts.Setup(a => a.Create(_case.Agent)).Returns("agent-token");
        accounts.Setup(a => a.Rotate(_case.Agent, 7)).Returns("rotated-token");
        accounts.Setup(a => a.Credentials(_case.Agent)).Returns(new CredentialActivity(id, 12, null, null, null));
        var until = _case.State.AsOf.AddHours(1);
        accounts.Setup(a => a.StartHandover(_case.Agent, new HandoverWindow(until), 8)).Returns("next-token");
        var agent = new { agent = "bot" };
        var issued = await SendAsync("POST", "/api/agents", agent);
        Assert.Equal("agent-token", Assert.Single(issued.EnumerateObject()).Value.GetString());
        var rotated = await SendAsync("POST", "/api/agents/{agent}/rotate",
            values: agent, query: "?revision=7");
        Assert.Equal("rotated-token", rotated.GetProperty("token").GetString());
        var handover = await SendAsync("POST", "/api/agents/{agent}/handover",
            new { until }, agent, "?revision=8");
        Assert.Equal("next-token", handover.GetProperty("token").GetString());
        var details = await SendAsync("GET", "/api/agents/{agent}/credentials", values: agent);
        Assert.Equal(id.Value.ToString("N"), details.GetProperty("current").GetString());
        Assert.False(details.TryGetProperty("token", out _));
        var token = await SendAsync("POST", "/api/operators",
            new { name = "alice", permission = OperatorAccount.REVIEW });
        Assert.Equal("operator-token", token.GetProperty("token").GetString());
        var list = await SendAsync("GET", "/api/operators");
        Assert.Equal(registration.Value, list[0].GetProperty("registration").GetString());
        Assert.DoesNotContain("operator-token", list.GetRawText());
        await SendAsync("DELETE", "/api/operators/{name}", values: new { name = "alice" },
            query: "?registration=" + registration.Value, status: 204);
        accounts.Verify(a => a.RevokeOperator(alice.Id, registration));
        Assert.DoesNotContain("sample-token", new TokenResponse("sample-token").ToString());
    }

    [Theory]
    [InlineData("finish", false)]
    [InlineData("cancel", true)]
    public async Task OnlyExplicitHandoverActionsAffectTheSelectedCredentialAsync(
        string action, bool cancel)
    {
        var accounts = Port<IAccountAdministration>();
        var id = new CredentialId(Guid.NewGuid());
        var values = new { agent = "bot", current = id.Value.ToString(), action };
        const string route = "/agents/{agent}/handover/{current:guid}/{action}";
        await Assert.ThrowsAsync<ArgumentException>(() =>
            PostAsync(route, values: values with { action = "invalid" }));
        accounts.VerifyNoOtherCalls();
        await PostAsync(route, values: values);
        accounts.Verify(a => a.CloseHandover(_case.Agent, id, cancel), Times.Once);
    }

    [Fact]
    public async Task LimitsSuspensionsAndRemovalForwardTheObservedRevisionAsync()
    {
        const string revision = "?revision=7";
        var agent = new { agent = "bot", limit = "20", suspended = "true" };
        var service = new { source = "jira", limit = "4", disabled = "false" };
        await PostAsync("/agents/{agent}/budget/{limit:int}", values: agent, query: revision);
        await PostAsync("/agents/{agent}/suspension/{suspended:bool}", values: agent, query: revision);
        await PostAsync("/services/{source}/capacity/{limit:int}", values: service, query: revision);
        await PostAsync("/services/{source}/suspension/{disabled:bool}", values: service, query: revision);
        await SendAsync("DELETE", "/api/agents/{agent}", values: agent, query: revision, status: 204);
        await SendAsync("DELETE", "/api/services/{source}", values: service, query: revision, status: 204);
        var accounts = Port<IAccountAdministration>();
        accounts.Verify(a => a.Budget(_case.Agent, 20, 7));
        accounts.Verify(a => a.Suspend(_case.Agent, true, 7));
        accounts.Verify(a => a.Remove(_case.Agent, 7));
        var catalog = Port<ICatalogAdministration>();
        catalog.Verify(c => c.Capacity(_case.Service.Id, 4, 7));
        catalog.Verify(c => c.Disable(_case.Service.Id, false, 7));
        catalog.Verify(c => c.Disconnect(_case.Service.Id, 7));
    }

    [Fact]
    public async Task CatalogRoutesDistinguishRefreshRotationAndConfirmedChangesAsync()
    {
        var catalog = Port<ICatalogAdministration>();
        var source = _case.Service.Id;
        var request = new { source = "jira", endpoint = "https://issues.example.test/mcp", key = "test" };
        await PostAsync("/services", request);
        await PostAsync("/refresh", new { source = "jira" });
        await PostAsync("/refresh", new { source = "jira", key = "new" }, query: "?revision=8");
        catalog.Verify(c => c.ConnectAsync(It.Is<Service>(s =>
            s.Id == source && s.Endpoint == _case.Service.Endpoint),
            It.Is<ServiceKey>(k => k.Value == "test"), default));
        catalog.Verify(c => c.RefreshAsync(source, null, default, null));
        catalog.Verify(c => c.RefreshAsync(source, It.Is<ServiceKey>(k => k != null && k.Value == "new"), default, 8));
        var change = new CatalogChange(_case.Name, "Removed", ["reader"]);
        var review = new CatalogReview("check", 8, [change], ["smoke"]);
        catalog.Setup(c => c.Monitor(source)).Returns(new CatalogStatus(60, 2, 1, true, [change], 8));
        catalog.Setup(c => c.CompareAsync(source, default)).ReturnsAsync([change]);
        catalog.Setup(c => c.ReviewCatalogAsync(source, null, default)).ReturnsAsync(review);
        catalog.Setup(c => c.ReviewCatalogAsync(source, "check", default)).ReturnsAsync(review);
        var values = new { source = "jira", confirmation = "check", minutes = "15" };
        var observed = await SendAsync("GET", "/api/services/{source}/monitor", values: values);
        Assert.Equal(60, observed.GetProperty("minutes").GetInt32());
        await PostAsync("/services/{source}/monitor/{minutes:int}", values: values,
            query: "?revision=8&expectedMinutes=60");
        catalog.Verify(c => c.Schedule(source, 15, 8, 60));
        var diff = await SendAsync("POST", "/api/services/{source}/compare", values: values);
        Assert.Equal("Removed", diff[0].GetProperty("change").GetString());
        var preview = await SendAsync("POST", "/api/services/{source}/catalog", values: values);
        Assert.Equal("check", preview.GetProperty("confirmation").GetString());
        var result = await SendAsync("POST", "/api/services/{source}/catalog/{confirmation}", values: values);
        Assert.Equal(8, result.GetProperty("revision").GetInt64());
        catalog.Verify(c => c.ReviewCatalogAsync(source, "check", default), Times.Once);
    }

    [Fact]
    public async Task ReviewersDecideOnlyOnPendingRequestsAsync()
    {
        var admin = Port<IApprovalAdministration>();
        var approval = new Approval(new(Guid.NewGuid()), "bot", _case.Name, "global", "status",
            _case.State.AsOf, "Waiting", null, null);
        admin.Setup(a => a.Alerts()).Returns(new OperatorAlerts(3, 1, 0));
        admin.Setup(a => a.Approvals()).Returns([approval with { Status = "Approved", Reason = new("Verified") }]);
        admin.Setup(a => a.Waiting(true)).Returns([approval]);
        admin.SetupSequence(a => a.Waiting(false)).Returns([approval]).Returns([]);
        var alerts = await SendAsync("GET", "/api/alerts");
        Assert.Equal(1, alerts.GetProperty("expiring").GetInt32());
        var past = await SendAsync("GET", "/api/approvals");
        Assert.Equal("Verified", past[0].GetProperty("reason").GetString());
        var pending = await SendAsync("GET", "/api/approvals", query: "?expiring=true");
        Assert.Equal("Waiting", pending[0].GetProperty("status").GetString());
        var values = new { id = approval.Id.Value.ToString() };
        const string route = "/api/approvals/{id:guid}";
        var item = await SendAsync("GET", route, values: values);
        Assert.Equal(approval.Id.Value.ToString("N"), item.GetProperty("id").GetString());
        await PostAsync("/approvals/{id:guid}", new { approve = false, reason = "Outside scope" }, values);
        admin.Verify(a => a.Decide(approval.Id, false, new ApprovalReason("Outside scope")), Times.Once);
        await Assert.ThrowsAsync<ConflictException>(() => SendAsync("GET", route, values: values));
    }

    [Fact]
    public async Task UnresolvedCallsRetainTheirEvidenceAcrossLookupAndFindingAsync()
    {
        var audit = Port<IAuditAdministration>();
        var call = new CallRecord(_case.State.AsOf, _case.Agent, _case.Tool.Id,
            true, "Unknown", TimeSpan.FromMilliseconds(14))
        { Sequence = 9 };
        var timeline = new Timeline(call.Correlation, "10:00", "bot", _case.Name, "Unknown",
            new(Guid.NewGuid()), "alice", "Approved", new("Verified"), 42, "Sent", "Unknown")
        {
            Unresolved = true,
            Findings = [new("10:03", "alice", FindingOutcome.Unknown, new("CORE-42"))],
            Policy = new(7, "Granted", "reader", _case.Member.Version, _case.Grant.Version)
        };
        audit.Setup(a => a.Search(10, "bot", true)).Returns([call]);
        audit.Setup(a => a.Timeline(call.Correlation)).Returns(timeline);
        audit.Setup(a => a.LookupAsync(call.Correlation, default)).ReturnsAsync(new FindingOutcome("Applied"));
        var result = await SendAsync("GET", "/api/audit", query: "?before=10&query=bot&unresolved=true");
        Assert.Equal(call.Correlation, result[0].GetProperty("correlation").GetString());
        Assert.Equal(14, result[0].GetProperty("milliseconds").GetDouble());
        var values = new { correlation = call.Correlation };
        var trace = await SendAsync("GET", "/api/audit/{correlation}", values: values);
        Assert.Equal("CORE-42", trace.GetProperty("findings")[0].GetProperty("evidence").GetString());
        Assert.Equal(7, trace.GetProperty("policy").GetProperty("revision").GetInt64());
        var lookup = await SendAsync("POST", "/api/audit/{correlation}/lookup", values: values);
        Assert.Equal("Applied", lookup.GetProperty("outcome").GetString());
        await PostAsync("/audit/{correlation}/findings", new { result = "Applied", evidence = "CORE-43" }, values);
        audit.Verify(a => a.RecordFinding(call.Correlation, new FindingOutcome("Applied"),
            new EvidenceReference("CORE-43")), Times.Once);
    }

    [Fact]
    public async Task DraftComparisonUsesTheSelectedAgentAndPublishesOnlyOnRequestAsync()
    {
        var editor = Port<IPolicyEditor>();
        var draft = Preview();
        editor.Setup(e => e.Stage(7, It.Is<ImmutableArray<PolicyEdit>>(edits =>
            edits.Single().Key == _case.Revoke.Key && !edits.Single().Enabled))).Returns(draft);
        editor.Setup(e => e.Compare(draft.Id, _case.Agent, _case.Name,
            It.Is<ImmutableArray<Argument>>(args => args.SequenceEqual(_case.Arguments))))
            .Returns((new AccessDecision("Matched", (_case.Member, _case.Grant)), new AccessDecision("Revoked")));
        editor.Setup(e => e.Reverse(draft.Id)).Returns(draft with { Source = "Reversal" });
        var grant = new { source = "jira", role = "reader", tool = "move", rules = Array.Empty<RuleContract>() };
        var edits = new[] { new { kind = "grant", enabled = false, grant } };
        var saved = await SendAsync("POST", "/api/drafts", new { revision = 7, edits });
        Assert.Equal(draft.Id.Value, saved.GetProperty("id").GetGuid());
        var values = new { id = draft.Id.Value.ToString() };
        var sample = new { agent = "bot", tool = _case.Name, arguments = new { status = "Open" } };
        var diff = await SendAsync("POST", "/api/drafts/{id:guid}/test", sample, values);
        Assert.Equal("Allow", diff.GetProperty("beforeResult").GetString());
        Assert.Equal("Deny", diff.GetProperty("afterResult").GetString());
        Assert.Equal("Revoked", diff.GetProperty("afterReason").GetString());
        editor.Verify(e => e.Publish(It.IsAny<DraftId>()), Times.Never);
        await PostAsync("/drafts/{id:guid}/publish", values: values);
        editor.Verify(e => e.Publish(draft.Id), Times.Once);
        var reverse = await SendAsync("POST", "/api/drafts/{id:guid}/reverse", values: values);
        Assert.Equal("Reversal", reverse.GetProperty("source").GetString());
    }

    [Fact]
    public async Task BaselineEditsPreserveBothBaselineVersionAndLiveRevisionAsync()
    {
        var editor = Port<IPolicyEditor>();
        var baseline = RoleBaseline.Pin(_case.Workspace(), "normal", 2, _case.Role, "alice");
        var key = _case.Revoke.Key;
        var difference = new RoleDifference("Added", null, _case.Workspace().Capture(_case.Revoke), false, [], 9);
        editor.Setup(e => e.Pin("normal", _case.Role, 7, 1)).Returns(baseline);
        editor.Setup(e => e.Baselines()).Returns([new("normal", 2, "reader", "alice", 7)]);
        editor.Setup(e => e.CompareRole("normal", 2)).Returns(new RoleComparison(baseline, 9, true, [difference]));
        editor.Setup(e => e.Correct("normal", 2, 9, It.Is<ImmutableArray<string>>(k => k.Single() == key)))
            .Returns(Preview());
        var pin = new { name = "normal", role = "reader", revision = 7, replace = 1 };
        var saved = await SendAsync("POST", "/api/baselines", pin);
        Assert.Single(saved.GetProperty("entries").EnumerateArray());
        var list = await SendAsync("GET", "/api/baselines");
        Assert.Equal(2, list[0].GetProperty("version").GetInt64());
        var values = new { name = "normal", version = "2" };
        var diff = await SendAsync("GET", "/api/baselines/{name}/{version:long}", values: values);
        Assert.Equal("Added", diff.GetProperty("differences")[0].GetProperty("kind").GetString());
        var until = _case.State.AsOf.AddDays(1);
        await PostAsync("/baselines/{name}/{version:long}/exceptions",
            new { revision = 9, key, reason = "Temporary", until }, values);
        editor.Verify(e => e.Except("normal", 2, 9, key, "Temporary", until));
        var staged = await SendAsync("POST", "/api/baselines/{name}/{version:long}/correct",
            new { revision = 9, keys = new[] { key } }, values);
        Assert.Equal("Draft", staged.GetProperty("source").GetString());
        editor.Verify(e => e.Publish(It.IsAny<DraftId>()), Times.Never);
    }

    [Fact]
    public async Task HistoryAndReviewDraftsKeepTheSelectedVersionsAsync()
    {
        var editor = Port<IPolicyEditor>();
        var draft = Preview();
        var key = _case.Revoke.Key;
        var version = _case.Grant.Version!.Value;
        var history = new HistoryQuery(12, 7, "alice", "bot", "reader", _case.Name, version);
        var point = _case.Workspace().Capture(_case.Revoke);
        var change = new Change(_case.State.AsOf, "alice", "Grant", _case.Name);
        var delta = new PolicyDelta(point with { Edit = _case.Revoke }, point);
        editor.Setup(e => e.History(history)).Returns([new(7, change, [delta])]);
        editor.Setup(e => e.Revert(7, It.Is<ImmutableArray<string>>(k => k.Single() == key))).Returns(draft);
        editor.Setup(e => e.StageReview(7, 30, It.Is<ImmutableArray<PermissionVersion>>(
            v => v.Single().Value == version), null)).Returns(draft);
        var revisions = await SendAsync("GET", "/api/policy-history",
            query: $"?before=12&revision=7&actor=alice&agent=bot&role=reader&tool={_case.Name}&version={version}");
        Assert.Equal("alice", revisions[0].GetProperty("summary").GetProperty("actor").GetString());
        Assert.Single(revisions[0].GetProperty("changes").EnumerateArray());
        var reverse = await SendAsync("POST", "/api/policy-history/{revision:long}/reverse",
            new[] { key }, new { revision = "7" });
        Assert.Equal(draft.Id.Value, reverse.GetProperty("id").GetGuid());
        var staged = await SendAsync("POST", "/api/access-review/drafts",
            new { revision = 7, days = 30, versions = new[] { version } });
        Assert.Equal(draft.Approvals[0].Value.ToString("N"), staged.GetProperty("approvals")[0].GetString());
    }

    [Fact]
    public async Task ProposalReviewKeepsIdentitySeparateFromTheDraftAndRequiresANamedOperatorAsync()
    {
        const string review = "/api/proposals/{id:guid}/{version:long}/review";
        var policies = _routes.Find("POST", review).Metadata.GetOrderedMetadata<AuthorizationPolicy>();
        Assert.Contains(policies.SelectMany(p => p.Requirements),
            item => item is Microsoft.AspNetCore.Authorization.Infrastructure.ClaimsAuthorizationRequirement claim
                && claim.ClaimType == System.Security.Claims.ClaimTypes.NameIdentifier);
        var editor = Port<IPolicyEditor>();
        var draft = Preview();
        var plan = new ProposalPlan(7, [_case.Workspace().Capture(_case.Revoke)], [_case.Revoke], "Draft", null, null);
        var pending = new Proposal(new(Guid.NewGuid()), 3, "Remove grant", "alice", _case.State.AsOf, plan)
        {
            Status = "Submitted",
            Submission = new(7, draft.Until, [.. draft.Impact], draft.Approvals, [])
        };
        editor.Setup(e => e.Inbox()).Returns([pending]);
        editor.Setup(e => e.ReviewRequest(pending.Id, 3)).Returns(draft);
        editor.Setup(e => e.Inspect(pending.Id, 3)).Returns(ProposalComparison.Inspect(pending, _case.Workspace()));
        var inbox = await SendAsync("GET", "/api/proposals/inbox");
        Assert.Equal(pending.Id.Value, inbox[0].GetProperty("id").GetGuid());
        Assert.Equal(7, inbox[0].GetProperty("submission").GetProperty("revision").GetInt64());
        var values = new { id = pending.Id.Value.ToString(), version = "3", action = "return" };
        var comparison = await SendAsync("GET", "/api/proposals/{id:guid}/{version:long}", values: values);
        Assert.Empty(comparison.GetProperty("conflicts").EnumerateArray());
        var response = await SendAsync("POST", review, values: values);
        Assert.Equal(draft.Id.Value, response.GetProperty("id").GetGuid());
        await PostAsync("/proposals/{id:guid}/{version:long}/actions/{action}", values: values);
        editor.Verify(e => e.Respond(pending.Id, 3, "return"));
        editor.Verify(e => e.Publish(It.IsAny<DraftId>()), Times.Never);
    }

    [Fact]
    public async Task OpenApiRegistrationAppliesOnlyTheSelectedFieldsAndExplicitKeyAsync()
    {
        var catalog = Port<ICatalogAdministration>();
        var document = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "tracker.json"));
        var request = new ImportRequest(document, "tracker", "https://tracker.example.test", "summary",
            "project", ["openCount"], "service-key", 7);
        await PostAsync("/openapi", request);
        catalog.Verify(c => c.Import(It.Is<Service>(s => s.Id.Value == "tracker" && s.Revision == 7 &&
            s.Binding != null && s.Binding.Fields.Single() == "openCount"),
            It.Is<ServiceKey>(key => key.Value == "service-key"), true), Times.Once);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            PostAsync("/openapi", request with { Fields = ["unknown"] }));
        catalog.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProposalSubmissionAndDiscardUseTheVersionObservedInTheBackofficeAsync()
    {
        var editor = Port<IPolicyEditor>();
        var id = new ProposalId(Guid.NewGuid());
        var values = new { id = id.Value.ToString(), version = "3" };
        await PostAsync("/proposals/{id:guid}/{version:long}/submit", values: values);
        editor.Verify(e => e.Submit(id, 3), Times.Once);
        await SendAsync("DELETE", "/api/proposals/{id:guid}/{version:long}",
            values: new { id = id.Value.ToString(), version = "4" }, status: 204);
        editor.Verify(e => e.Discard(id, 4), Times.Once);
        editor.VerifyNoOtherCalls();
    }

    private PolicyPreview Preview() =>
        new(new(Guid.NewGuid()), ["Revoke access"], [_case.Name], [new(Guid.NewGuid())], _case.State.AsOf);

    private Mock<T> Port<T>() where T : class =>
        Mock.Get(_scope.ServiceProvider.GetRequiredService<T>());

    private Task PostAsync(string route, object? body = null, object? values = null, string query = "") =>
        SendAsync("POST", "/api" + route, body, values, query, 204);

    private async Task<JsonElement> SendAsync(
        string method, string route, object? body = null, object? values = null,
        string query = "", int status = 200)
    {
        // Execute just the registered delegate. No listener, middleware or database runs.
        var endpoint = _routes.Find(method, route);
        var context = new DefaultHttpContext { RequestServices = _scope.ServiceProvider };
        context.Request.Method = method;
        context.Request.RouteValues = new RouteValueDictionary(values);
        context.Request.QueryString = new QueryString(query);
        using var input = new MemoryStream(body == null
            ? [] : JsonSerializer.SerializeToUtf8Bytes(body, JsonSerializerOptions.Web));
        if (body != null)
        {
            context.Request.ContentType = "application/json";
            context.Request.ContentLength = input.Length;
            context.Request.Body = input;
            context.Features.Set(Mock.Of<IHttpRequestBodyDetectionFeature>(f => f.CanHaveBody));
        }
        using var output = new MemoryStream();
        context.Response.Body = output;
        await endpoint.RequestDelegate!(context);
        Assert.Equal(status, context.Response.StatusCode);
        return output.Length == 0 ? default : JsonElement.Parse(output.ToArray());
    }

    private readonly AdminRoutes _routes;
    private readonly IServiceScope _scope;
    private readonly PolicyScenario _case = new();
}
