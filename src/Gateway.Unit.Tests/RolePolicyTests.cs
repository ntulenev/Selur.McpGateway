using Selur.McpGateway.Models.Access;

using System.Collections.Immutable;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class RolePolicyTests
{
    [Theory]
    [InlineData("Open", null)]
    [InlineData("Open,Closed", "Broadened")]
    [InlineData("Closed", "Mixed")]
    [InlineData("missing", "Removed")]
    [InlineData("disabled", "Incompatible")]
    [InlineData("expired", "Expired")]
    [InlineData("temporary", "Narrowed")]
    public void PinsClassifyScopeAndRestrictCorrections(string value, string? kind)
    {
        var baseline = RoleBaseline.Pin(_case.Workspace(), "core", 3, _case.Role, "admin");
        Assert.Single(baseline.Entries);
        var grant = new Grant(_case.Role, _case.Tool, PolicyScenario.Rules(value switch
        {
            "temporary" or "expired" => ["Open"],
            _ => value.Split(',')
        }))
        {
            Expires = value switch
            {
                "expired" => _case.State.AsOf,
                "temporary" => _case.State.AsOf.AddDays(1),
                _ => null
            }
        };
        var state = _case.State with
        {
            Grants = value == "missing" ? [] : [grant],
            Tools = value == "disabled" ? [] : [_case.Tool]
        };
        var differences = baseline.Compare(_case.Workspace(state));
        if (kind == null)
        {
            Assert.Empty(differences);
            return;
        }
        var diff = Assert.Single(differences);
        Assert.Equal(kind, diff.Kind);
        var comparison = new RoleComparison(baseline, 7, true, differences);
        var key = diff.Observed.Edit.Key;
        Assert.Throws<ConflictException>(() => comparison.Select(6, [key]));
        Assert.Throws<ArgumentException>(() => comparison.Select(7, [key, key]));
        if (kind is "Broadened" or "Narrowed")
        {
            var edit = Assert.Single(comparison.Select(7, [key]));
            Assert.Equal("Open", Assert.Single(Assert.Single(edit.Rules).Values));
            Assert.NotNull(edit.Correction);
            Assert.Empty(baseline.Compare(_case.Workspace(edit.Apply(state).Directory)));
        }
        else
            Assert.Throws<ConflictException>(() => comparison.Select(7, [key]));
    }

    [Fact]
    public void LocalExceptionsCannotOutliveTheirPermission()
    {
        var now = _case.State.AsOf;
        var expiring = new Grant(_case.Role, _case.Tool, _case.Grant.Rules)
        {
            Expires = now.AddHours(2)
        };
        var workspace = _case.Workspace(_case.State with { Grants = [expiring] });
        var baseline = RoleBaseline.Pin(workspace, "core", 1, _case.Role, "owner");
        var added = Assert.Single((baseline with { Entries = [] }).Compare(workspace));
        Assert.Equal("Added", added.Kind);
        var point = added.Observed;
        var exception = DriftException.Create("me", "Incident", now.AddHours(1), now, point);
        Assert.False((added with { Exception = exception }).CanCorrect);
        Assert.Throws<ConflictException>(() =>
            DriftException.Create("me", "Incident", now.AddHours(2), now, point));
        Assert.Throws<ArgumentException>(() =>
            DriftException.Create("me", "invalid", now.AddHours(1), now, point));
        Assert.Throws<ConflictException>(() =>
            RoleBaseline.Pin(workspace, "core", 1, new("unknown"), "admin"));
    }

    [Fact]
    public void TemplateMappingPreservesRulesAndRejectsChangedControlsOrUnknownTargets()
    {
        var state = _case.State;
        var role = new RoleId("local");
        string name = _case.Name;
        ImmutableArray<SourceMapping> map = [new("jira", "jira")];
        var template = RoleTemplate.Export(state, _case.Role, [name]);
        var grant = Assert.Single(template.Grants);
        Assert.Empty(template.Import(state, _case.Role, map, [name]));
        var edit = Assert.Single(template.Import(state, role, map, [name]));
        Assert.Equal(name, edit.Origin);
        Assert.Equal(role, edit.Role);
        Assert.Equal("Open", Assert.Single(Assert.Single(edit.Rules).Values));
        Assert.Throws<ArgumentException>(() => RoleTemplate.Export(state, role, [name, name]));
        Assert.Throws<ConflictException>(() => RoleTemplate.Export(state, role, [name]));
        Assert.Throws<ConflictException>(() => template.Import(state, role, [new("jira", "missing")], [name]));
        Assert.Throws<ConflictException>(() => template.Import(state with { Tools = [] }, role, map, [name]));
        Assert.Throws<ArgumentException>(() => template.Import(state, role, map, ["other"]));
        Assert.Throws<ArgumentException>(() => template.Import(state, role, [.. map, .. map], [name]));
        Assert.Throws<ConflictException>(() => grant.Resolve(role, _case.Tool with { Schema = "{}" }, state.AsOf));
        Assert.Throws<ConflictException>(() => grant.Resolve(role, _case.Tool with { Review = true }, state.AsOf));
        Assert.Throws<ConflictException>(() =>
            (grant with { Expires = state.AsOf.AddDays(1).ToOffset(TimeSpan.FromHours(2)) })
                .Resolve(role, _case.Tool, state.AsOf));
        Assert.Throws<ArgumentException>(() =>
            (grant with { Rules = default }).Resolve(role, _case.Tool, state.AsOf));
    }

    [Fact]
    public void ResolutionRejectsRecreatedRegistrationsEvenWithExplicitConsent()
    {
        var workspace = _case.Workspace();
        var draft = PolicyDraft.Create(_case.State, [_case.Revoke, _case.Unassign], []);
        var plan = ProposalPlan.Capture(workspace, draft);
        var proposal = new Proposal(new(Guid.NewGuid()), 1, "Pin", "admin", _case.State.AsOf, plan);
        var key = _case.Revoke.Key;
        var changed = workspace with { Generations = workspace.Generations.Add(key, 1) };
        var comparison = ProposalComparison.Inspect(proposal, changed);
        Assert.Equal(key, Assert.Single(comparison.Conflicts));
        Assert.Throws<ConflictException>(() => comparison.Resolve(7, [], []));
        Assert.Throws<ConflictException>(() => comparison.Resolve(7, [key], [key]));
        Assert.Equal(_case.Unassign, Assert.Single(comparison.Resolve(7, [], [key])));
        Assert.Equal(2, comparison.Resolve(7, [key], []).Length);
        var recreated = workspace with { Registrations = workspace.Registrations.Clear() };
        Assert.Throws<ConflictException>(() =>
            ProposalComparison.Inspect(proposal, recreated).Resolve(7, [key], []));
        Assert.Throws<ConflictException>(() =>
            ProposalPlan.Capture(_case.Workspace(_case.State with { Revision = 8 }), draft));
        Assert.Throws<ConflictException>(() => comparison.Resolve(7, [], [key, _case.Unassign.Key]));
        Assert.Throws<ConflictException>(() => proposal.Respond("withdraw", true));
        var pending = proposal with { Status = "Submitted" };
        Assert.Equal("Withdrawn", pending.Respond("withdraw", true));
        Assert.Equal("Changes requested", pending.Respond("return", false));
        Assert.Equal("Declined", pending.Respond("decline", false));
        Assert.Throws<ConflictException>(() => pending.Respond("decline", true));
        Assert.Throws<ArgumentException>(() => Proposal.Label("one\ntwo"));
    }

    [Fact]
    public void SubmissionChecksDeadlineRevisionImpactApprovalsAndSuiteContent()
    {
        var draft = PolicyDraft.Create(_case.State, [_case.Review], []);
        var check = _case.Suite("Require review").Check(draft.Before, draft.After);
        Assert.True(check.Passed);
        var preview = draft.Preview with { Checks = [check] };
        var submission = new Submission(7, preview.Until, [.. preview.Impact], [], [check]);
        var now = _case.State.AsOf;
        submission.Verify(7, preview, now);
        Assert.Throws<ConflictException>(() => submission.Verify(8, preview, now));
        Assert.Throws<ConflictException>(() => submission.Verify(7, preview, preview.Until));
        foreach (var altered in new[]
        {
            preview with { Impact = [] }, preview with { Approvals = [new(Guid.NewGuid())] },
            preview with { Checks = [] }, preview with { Checks = [check with { Name = "x" }] },
            preview with { Checks = [check with { Version = 3 }] },
            preview with { Checks = [check with { Required = false }] },
            preview with { Checks = [check with { Results = [] }] }
        })
            Assert.Throws<ConflictException>(() => submission.Verify(7, altered, now));
    }

    private readonly PolicyScenario _case = new();
}
