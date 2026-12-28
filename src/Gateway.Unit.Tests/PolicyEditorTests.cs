using System.Collections.Immutable;

using Moq;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Logic;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class PolicyEditorTests
{
    public PolicyEditorTests()
    {
        _policy.Setup(s => s.Read()).Returns(_case.State);
        _policy.Setup(s => s.Workspace()).Returns(_case.Workspace());
        _policy.Setup(s => s.Suites()).Returns([_case.Suite()]);
        _reviews.Setup(s => s.ActiveReviews()).Returns([]);
        _actor.SetupGet(s => s.Name).Returns("admin");
    }

    [Fact]
    public void PublicationCachesTheInverseForTheSameOperatorAndRevisionOnly()
    {
        using var editor = Create();
        Assert.Throws<ConflictException>(() => editor.Stage(6, [_case.Revoke]));
        var preview = editor.Stage(7, [_case.Revoke]);
        Assert.False(Assert.Single(preview.Checks).Passed);
        var decisions = editor.Compare(preview.Id, _case.Agent, _case.Name, _case.Arguments);
        Assert.Equal("Allow", decisions.Before.Result);
        Assert.Equal("Deny", decisions.After.Result);
        _actor.SetupGet(a => a.Registration).Returns("another");
        Assert.Throws<ConflictException>(() => editor.Publish(preview.Id));
        _policy.Verify(s => s.Publish(It.IsAny<PolicyDraft>()), Times.Never);
        _actor.SetupGet(a => a.Registration).Returns((string?)null);
        _policy.Setup(s => s.Publish(It.IsAny<PolicyDraft>())).Returns(8);
        editor.Publish(preview.Id);
        Assert.Throws<ConflictException>(() => editor.Publish(preview.Id));
        var after = _case.State with { Grants = [], Revision = 8 };
        _policy.Setup(s => s.Read()).Returns(after);
        var undo = editor.Reverse(preview.Id);
        Assert.Equal("Reversal of revision 8", undo.Source);
        Assert.True(Assert.Single(undo.Checks).Passed);
        _clock.Now = preview.Until;
        Assert.Throws<ConflictException>(() => editor.Reverse(preview.Id));
        Assert.Throws<ConflictException>(() => editor.Publish(undo.Id));
    }

    [Fact]
    public void SavedReviewResumesWithTheSameDeadlineAndPeerMustRecheckSubmission()
    {
        using var editor = Create();
        var now = _clock.Now;
        var until = now.AddHours(1);
        var report = AccessReport.Create(_case.State, now.AddDays(-7), now.AddDays(-8),
            false, new Dictionary<PermissionVersion, AccessUse>());
        _reports.Setup(r => r.AccessReview(7)).Returns(report);
        var preview = editor.StageReview(7, 7, [_case.Grant.Version!], until);
        Assert.Equal("Access review", preview.Source);
        _proposals.Setup(p => p.Save("Shorten", It.IsAny<ProposalPlan>()))
            .Returns((string title, ProposalPlan plan) =>
                new Proposal(new(Guid.NewGuid()), 1, title, "alice", now, plan));
        var saved = editor.Save(preview.Id, " Shorten ");
        Assert.Equal(7, saved.Plan.Days);
        Assert.Equal(until, saved.Plan.Until);
        _proposals.Setup(p => p.Proposals()).Returns([saved]);
        Assert.Throws<ConflictException>(() => editor.Inspect(saved.Id, 0));
        var resumed = editor.Resume(saved.Id, 1, 7, [], []);
        Assert.Equal(until, resumed.Review!.Until);
        Submission? snapshot = null;
        _proposals.Setup(p => p.Submit(saved.Id, 1, It.IsAny<Submission>()))
            .Callback<ProposalId, long, Submission>((_, _, value) => snapshot = value);
        editor.Submit(saved.Id, 1);
        Assert.NotNull(snapshot);
        var submitted = saved with { Submission = snapshot, Status = "Submitted" };
        _proposals.Setup(p => p.Inbox()).Returns([submitted]);
        _clock.Now = now.AddMinutes(1);
        _policy.Setup(r => r.Read()).Returns(_case.State with { AsOf = _clock.Now });
        var peer = editor.ReviewRequest(saved.Id, 1);
        Assert.Equal("alice", peer.Proposal!.Author);
        Assert.Equal(snapshot.Until, peer.Until);
        Assert.Throws<ConflictException>(() => editor.Save(peer.Id, "Copy"));
        _clock.Now = snapshot.Until;
        Assert.Throws<ConflictException>(() => editor.ReviewRequest(saved.Id, 1));
        editor.Respond(saved.Id, 1, "return");
        _proposals.Verify(s => s.Respond(saved.Id, 1, "return"));
    }

    [Fact]
    public void ImportsAndCorrectionsStageOnlyChangedTargets()
    {
        using var editor = Create();
        var template = editor.Export(_case.Role, [_case.Name]);
        ImmutableArray<SourceMapping> map = [new("jira", "jira")];
        var same = editor.Import(template, _case.Role, map, [_case.Name]);
        Assert.Null(same.Comparison);
        Assert.Contains("bot", Assert.Single(same.Members));
        var other = editor.Import(template, new("other"), map, [_case.Name]);
        Assert.Equal("Template reader", other.Comparison!.Source);
        var baseline = RoleBaseline.Pin(_case.Workspace(), "core", 1, _case.Role, "admin");
        var wider = _case.State with
        {
            Grants = [new(_case.Role, _case.Tool, PolicyScenario.Rules())]
        };
        var differences = baseline.Compare(_case.Workspace(wider));
        _baselines.Setup(s => s.CompareRole("core", 1))
            .Returns(new RoleComparison(baseline, 7, true, differences));
        _policy.Setup(s => s.Read()).Returns(wider);
        var corrected = editor.Correct("core", 1, 7, [_case.Revoke.Key]);
        Assert.Equal("Baseline core v1", corrected.Source);
        Assert.StartsWith("Changes", Assert.Single(corrected.Impact));
    }

    [Fact]
    public void RevertUsesRetainedChangesAndRefusesMissingHistory()
    {
        using var editor = Create();
        var original = _case.Workspace();
        var disabled = _case.Workspace(_case.State with { Grants = [] });
        var delta = new PolicyDelta(original.Capture(_case.Revoke), disabled.Capture(_case.Revoke));
        var revision = new PolicyRevision(7, new(_clock.Now, "admin", "remove", "rule"), [delta]);
        _policy.Setup(s => s.History(It.IsAny<HistoryQuery>())).Returns([]);
        Assert.Throws<ConflictException>(() => editor.Revert(6, [_case.Revoke.Key]));
        var query = new HistoryQuery(Revision: 7);
        _policy.Setup(s => s.History(query)).Returns([revision]);
        _policy.Setup(s => s.Workspace()).Returns(disabled);
        var preview = editor.Revert(7, [_case.Revoke.Key]);
        Assert.StartsWith("Gains", Assert.Single(preview.Impact));
    }

    [Fact]
    public void ProposalNamesAreValidatedBeforeTheStoreReceivesAnEdit()
    {
        using var editor = Create();
        var id = new ProposalId(Guid.NewGuid());
        Assert.Throws<ArgumentException>(() => editor.Rename(id, 4, "bad\nname"));
        _proposals.VerifyNoOtherCalls();
        editor.Rename(id, 4, "  Review scope ");
        editor.Discard(id, 5);
        _proposals.Verify(p => p.Rename(id, 4, "Review scope"), Times.Once);
        _proposals.Verify(p => p.Discard(id, 5), Times.Once);
    }

    [Fact]
    public void PinAndExceptionUseTheObservedBaselineVersionAndHistoryFilters()
    {
        using var editor = Create();
        var version = new BaselineVersion("core", 3, "reader", "alice", 7);
        _baselines.Setup(s => s.Baselines()).Returns([version]);
        var original = Assert.Single(editor.Baselines());
        var next = RoleBaseline.Pin(_case.Workspace(), "core", 4, _case.Role, "bob");
        _baselines.Setup(s => s.Pin("core", _case.Role, 7, 3)).Returns(next);
        var updated = editor.Pin(original.Name, new(original.Role), original.Revision, original.Version);
        var until = _clock.Now.AddHours(1);
        editor.Except(updated.Name, updated.Version, 8, _case.Revoke.Key, "Migration", until);
        _baselines.Verify(s => s.Except("core", 4, 8, _case.Revoke.Key, "Migration", until));
        var query = new HistoryQuery(12, null, original.Author, "bot", original.Role, _case.Name, "3");
        _policy.Setup(s => s.History(query)).Returns([]);
        Assert.Empty(editor.History(query));
        _policy.Verify(s => s.History(new HistoryQuery(12, null, "alice", "bot", "reader",
            "jira__move", "3")), Times.Once);
    }

    private PolicyEditor Create() => new(_policy.Object, _reviews.Object, _reports.Object,
        _baselines.Object, _actor.Object, _clock, _proposals.Object);

    private readonly PolicyScenario _case = new();
    private readonly TestClock _clock = new();
    private readonly Mock<IPolicyStore> _policy = new();
    private readonly Mock<IApprovalStore> _reviews = new();
    private readonly Mock<IAccessReportReader> _reports = new();
    private readonly Mock<IBaselineStore> _baselines = new();
    private readonly Mock<ICurrentOperator> _actor = new();
    private readonly Mock<IProposalStore> _proposals = new();
}
