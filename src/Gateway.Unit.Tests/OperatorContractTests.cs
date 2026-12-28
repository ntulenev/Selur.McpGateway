using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class OperatorContractTests
{
    [Fact]
    public void AuditTimelinePreservesCompactReferencesEvidenceAndReviewLabels()
    {
        var approval = new Approval(new(Guid.NewGuid()), "bot", _case.Name, "global",
            "status", _case.State.AsOf, "Approved", "admin", new("Verified"));
        var summary = ApprovalResponse.From(approval);
        var call = new CallRecord(_case.State.AsOf, _case.Agent, _case.Tool.Id,
            true, "Succeeded", TimeSpan.FromMilliseconds(20))
        { Sequence = 9 };
        var response = AdminMapper.Call(call);
        Assert.Equal(9, response.Sequence);
        Assert.Equal(call.Correlation, response.Correlation);
        Assert.Equal(_case.Name, response.Tool);
        Assert.Equal("Unknown tool", AdminMapper.Call(call with { Tool = null }).Tool);
        var timeline = new Timeline(call.Correlation, "now", "bot", _case.Name, "Succeeded",
            approval.Id, "admin", "Approved", approval.Reason, 1, "sent", "applied")
        {
            Findings = [new("now", "admin", new("Applied"), new("OPS-1"))],
            Policy = new(7, "Complete grant", "reader", _case.Member.Version, _case.Grant.Version)
        };
        var details = TimelineResponse.From(timeline);
        Assert.Equal(approval.Id.Value.ToString("N"), summary.Id);
        Assert.Equal(summary.Id, details.Reference);
        Assert.Equal("Verified", details.Reason);
        Assert.Equal(details.Reason, summary.Reason);
        Assert.Equal(_case.Grant.Version!.Value, details.Policy!.GrantVersion);
        Assert.Equal("OPS-1", Assert.Single(details.Findings).Evidence);
        Assert.Equal("Applied", details.Findings[0].Result);
        var legacy = TimelineResponse.From(timeline with { Reason = null, Reference = null, Policy = null });
        Assert.Null(legacy.Policy);
        Assert.Null(legacy.Reference);
        Assert.Null(legacy.Reason);
        Assert.Equal(1, OperatorAlertsResponse.From(new(4, 2, 1)).Unresolved);
        Assert.Equal(3, DeliveryStatusResponse.From(new(true, 1, 2, 3)).Exhausted);
    }

    [Fact]
    public void CatalogAndCredentialResponsesPreserveIdentityAndOptionalHistory()
    {
        var current = new CredentialId(Guid.NewGuid());
        var previous = new CredentialId(Guid.NewGuid());
        var details = CredentialActivityResponse.From(new(current, 2, previous, 1, 3));
        Assert.Equal(previous.Value.ToString("N"), details.Previous);
        Assert.Equal(current.Value.ToString("N"), details.Current);
        Assert.Null(CredentialActivityResponse.From(new(current, 2, null, null, null)).Previous);
        var change = new CatalogChange(_case.Name, "Removed", ["reader"]);
        var review = CatalogReviewResponse.From(new("confirmation", 7, [change], ["smoke"]));
        var status = CatalogStatusResponse.From(new(5, 1, 1, false, [change], 7));
        change.Roles[0] = "other";
        Assert.Equal("reader", Assert.Single(Assert.Single(status.Changes).Roles));
        Assert.Equal("reader", Assert.Single(Assert.Single(review.Changes).Roles));
        Assert.Equal("smoke", Assert.Single(review.Examples));
    }

    [Fact]
    public void PreviewAndProposalRetainTheReviewedImpactAndPermissionVersions()
    {
        var state = _case.State;
        var draft = PolicyDraft.Create(state, [_case.Revoke], []);
        var check = _case.Suite("Deny").Check(state, draft.After);
        var report = AccessReport.Create(state, state.AsOf.AddDays(-1), state.AsOf,
            false, new Dictionary<PermissionVersion, AccessUse>());
        var reference = new ProposalId(Guid.NewGuid());
        var preview = draft.Preview with
        {
            Checks = [check],
            Review = ReviewEvidence.Compare(draft, report, null),
            Proposal = new(reference, 2) { Author = "admin" },
            Approvals = [new(Guid.NewGuid())]
        };
        var result = TemplatePreviewResponse.From(new(["bot"], preview)).Comparison!;
        Assert.Equal("admin", result.Proposal!.Author);
        Assert.Equal(preview.Id.Value, result.Review!.DraftId);
        Assert.False(result.Review.Report.Complete);
        Assert.Equal("Deny", Assert.Single(Assert.Single(result.Checks).Results).After);
        var plan = ProposalPlan.Capture(_case.Workspace(), draft);
        var proposal = new Proposal(reference, 2, "Remove", "admin", state.AsOf, plan)
        {
            Submission = new(7, preview.Until, [.. preview.Impact], preview.Approvals, [check])
        };
        var comparison = ProposalComparisonResponse.From(
            ProposalComparison.Inspect(proposal, _case.Workspace()));
        var response = comparison.Proposal;
        Assert.Equal(reference.Value, response.Id);
        Assert.Equal(_case.Grant.Version!.Value, Assert.Single(comparison.Current).Version);
        Assert.Equal(_case.Name, Assert.Single(response.Plan.Edits).Tool!.Qualified);
        Assert.Equal(result.Approvals, response.Submission!.Approvals);
        Assert.Equal(preview.Impact, response.Submission.Impact);
        var delta = new PolicyDelta(plan.Original[0], _case.Workspace(draft.After).Capture(_case.Revoke));
        var change = new Change(state.AsOf, "admin", "remove", _case.Name) { Review = preview.Review };
        var revision = PolicyRevisionResponse.From(new(8, change, [delta]));
        Assert.True(Assert.Single(revision.Changes).SupportsReversal);
        Assert.False(revision.Changes[0].After.Edit.Enabled);
        Assert.Equal(result.Review.DraftId, revision.Summary.Review!.DraftId);
    }

    [Fact]
    public void BaselineDriftResponsesKeepObservedAndExpectedScopesDistinct()
    {
        var baseline = RoleBaseline.Pin(_case.Workspace(), "core", 3, _case.Role, "admin");
        var wider = _case.State with { Grants = [new(_case.Role, _case.Tool, PolicyScenario.Rules())] };
        var diff = Assert.Single(baseline.Compare(_case.Workspace(wider)));
        var comparison = new RoleComparison(baseline, 7, true, [diff]);
        var correction = Assert.Single(comparison.Select(7, [_case.Revoke.Key]));
        Assert.NotNull(PolicyEditResponse.From(correction).Correction);
        var response = RoleComparisonResponse.From(comparison);
        var item = Assert.Single(response.Differences);
        Assert.True(item.CanCorrect);
        Assert.Empty(Assert.Single(item.Observed.Edit.Rules).Values);
        Assert.Equal("Open", Assert.Single(Assert.Single(item.Expected!.Contract.Rules).Values));
        Assert.Equal(_case.Name, Assert.Single(response.Baseline.Entries).Contract.Tool);
        var exception = DriftException.Create("admin", "Migration",
            wider.AsOf.AddDays(1), wider.AsOf, diff.Observed);
        var deferred = RoleDifferenceResponse.From(diff with { Expected = null, Exception = exception });
        Assert.False(deferred.CanCorrect);
        Assert.Equal("Migration", deferred.Exception!.Reason);
    }

    private readonly PolicyScenario _case = new();
}
