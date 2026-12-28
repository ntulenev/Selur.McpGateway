using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class PolicyLifecycleTests
{
    [Fact]
    public void MixedDraftTracksEarliestDeadlineAndRestoresOriginalPermissions()
    {
        var time = _case.State.AsOf;
        var until = time.AddMinutes(2);
        var replacement = _case.Revoke with
        {
            Enabled = true,
            Rules = PolicyScenario.Rules("Open", "Closed"),
            Expires = until
        };
        var approval = new Approval(new(Guid.NewGuid()), "bot", _case.Name, "global",
            "status", time.AddMinutes(1), "Pending", null, null);
        var draft = PolicyDraft.Create(_case.State, [replacement, _case.Review], [approval]);
        Assert.Equal(approval.Expires, draft.Preview.Until);
        Assert.Equal(approval.Id, Assert.Single(draft.Preview.Approvals));
        Assert.StartsWith("Changes", Assert.Single(draft.Preview.Impact));
        Assert.Contains("until", draft.Preview.Changes.First());
        Assert.Contains("Closed", draft.Preview.Changes.First());
        Assert.Equal("Require review", Decision(draft.After));
        Assert.Null(draft.Inverse.First().Role);
        var restored = PolicyDraft.Create(draft.After, draft.Inverse, []).After;
        Assert.Equal("Allow", Decision(restored));
        var grant = Assert.Single(restored.Grants);
        Assert.Equal(_case.Grant.Origin, grant.Origin);
        Assert.Null(grant.Expires);
        Assert.Equal("Open", Assert.Single(Assert.Single(grant.Rules).Values));
    }

    [Fact]
    public void DirectEditsRequireTheObservedRegistrationSchemaAndIntent()
    {
        var workspace = _case.Workspace();
        var edit = new DirectPolicyWrite(new(7, false));
        var create = new DirectPolicyWrite(new(7, true));
        var active = workspace.Capture(_case.Revoke).Edit;
        var member = workspace.Capture(_case.Unassign).Edit;
        var absent = _case.Workspace(_case.State with { Grants = [] });
        Assert.False(edit.RequiresWrite(workspace, active));
        Assert.False(edit.RequiresWrite(workspace, member));
        Assert.True(edit.RequiresWrite(workspace, _case.Unassign));
        Assert.True(edit.RequiresWrite(workspace, member with
        {
            Assignment = _case.Member with { Expires = _case.State.AsOf.AddDays(1) }
        }));
        Assert.True(create.RequiresWrite(absent, active));
        Assert.False(new DirectPolicyWrite(null).RequiresWrite(absent, _case.Revoke));
        Assert.Throws<ConflictException>(() => create.RequiresWrite(workspace, active));
        Assert.Throws<ConflictException>(() => create.RequiresWrite(absent, _case.Revoke));
        Assert.Throws<ConflictException>(() => edit.RequiresWrite(absent, active));
        Assert.Throws<ConflictException>(() =>
            new DirectPolicyWrite(new(6, false)).RequiresWrite(workspace, active));
        Assert.Throws<ConflictException>(() =>
            (edit with { Schema = "{}" }).RequiresWrite(workspace, active));
        Assert.True((edit with { Schema = _case.Tool.Schema })
            .RequiresWrite(workspace, active with { Origin = "other" }));
    }

    [Fact]
    public void ReviewControlsDistinguishMissingEmptyAndSelectedProjections()
    {
        var workspace = _case.Workspace();
        var live = workspace.Capture(_case.Review);
        Assert.True(live.TrustedText);
        var edit = new DirectPolicyWrite(null);
        Assert.False(edit.RequiresWrite(workspace, live.Edit));
        Assert.True(edit.RequiresWrite(workspace, _case.Review));
        Assert.False((edit with { Projection = [] }).RequiresWrite(workspace, live.Edit));
        var fields = edit with { Projection = [new("summary")] };
        Assert.True(fields.RequiresWrite(workspace, live.Edit));
        var unknown = workspace with { Registrations = workspace.Registrations.Clear() };
        Assert.Throws<ConflictException>(() => edit.RequiresWrite(unknown, live.Edit));
        var rest = _case.Service with
        {
            Binding = new("move", "/items/{id}", "id", ["title"], "{}")
        };
        var imported = _case.Workspace(_case.State with { Services = [rest] });
        var point = imported.Capture(live.Edit);
        Assert.False(point.TrustedText);
        Assert.Equal("title", Assert.Single(point.Projection!.Value).Value);
        Assert.Throws<ConflictException>(() => fields.RequiresWrite(imported, live.Edit));
    }

    [Fact]
    public void StaleReversalCannotRestoreRetiredAccessOrOverwriteNewerControls()
    {
        var workspace = _case.Workspace();
        var before = workspace.Capture(_case.Revoke);
        var after = _case.Workspace(_case.Revoke.Apply(_case.State).Directory);
        var delta = new PolicyDelta(before, after.Capture(_case.Revoke));
        var change = new Change(_case.State.AsOf, "admin", "remove", before.Edit.Target);
        var revision = new PolicyRevision(8, change, [delta]);
        var key = before.Edit.Key;
        Assert.Equal(before.Edit, Assert.Single(revision.Reverse(after, [key])));
        Assert.Throws<ArgumentException>(() => revision.Reverse(after, [key, key]));
        Assert.Throws<ConflictException>(() => revision.Reverse(after, ["unknown"]));
        Assert.Throws<ConflictException>(() => revision.Reverse(workspace, [key]));
        var expired = before with { Edit = before.Edit with { Expires = _case.State.AsOf } };
        Assert.Throws<ConflictException>(() =>
            (revision with { Changes = [new(expired, delta.After)] }).Reverse(after, [key]));
        var control = workspace.Capture(_case.Review);
        var projectionOnly = revision with { Changes = [new(control, control)] };
        Assert.Throws<ConflictException>(() =>
            projectionOnly.Reverse(workspace, [control.Edit.Key]));
    }

    [Fact]
    public void StandingReviewUsesExactVersionsAndDetectsSurvivingRoles()
    {
        var alternative = new RoleId("backup");
        var now = _case.State.AsOf;
        var extra = new Grant(alternative, _case.Tool, PolicyScenario.Rules())
        {
            Version = new(new string('a', 32)),
            Expires = now.AddDays(2)
        };
        var state = _case.State with
        {
            Assignments = [_case.Member, _case.Member with
            {
                Role = alternative, Version = new(new string('b', 32))
            }],
            Grants = [_case.Grant, extra]
        };
        var usage = new Dictionary<PermissionVersion, AccessUse>
        {
            [_case.Grant.Version!] = new(2, now)
        };
        var report = AccessReport.Create(state, now.AddDays(-7), now, false, usage);
        Assert.False(report.Complete);
        Assert.All(report.Entries, entry => Assert.True(entry.Effective));
        var selected = report.Select([_case.Grant.Version!, _case.Member.Version!]);
        Assert.Equal(2, selected.Entries.Sum(e => e.Usage.Count));
        var deadline = now.AddHours(1);
        var draft = PolicyDraft.Create(state, selected.Edits(state, deadline), []);
        var evidence = ReviewEvidence.Compare(draft, selected, deadline);
        Assert.Contains("via backup until", Assert.Single(evidence.Alternatives));
        Assert.Equal(deadline, draft.After.Assignments.First(a => a.Role == _case.Role).Expires);
        Assert.All(selected.Edits(state, null), edit => Assert.False(edit.Enabled));
        Assert.Throws<ConflictException>(() => report.Edits(state, extra.Expires));
        Assert.Throws<ConflictException>(() => selected.Edits(state with { Revision = 8 }, null));
        Assert.Throws<ConflictException>(() => selected.Edits(state with { Grants = [] }, null));
        Assert.Throws<ArgumentException>(() => report.Select([extra.Version, extra.Version]));
        Assert.Throws<ConflictException>(() => report.Select([new(new string('0', 32))]));
    }

    [Fact]
    public void InvalidCasesAndExpiredOrImprecisePermissionsNeverStage()
    {
        var suite = _case.Suite();
        suite.Validate();
        var test = Assert.Single(suite.Cases);
        var duplicate = test with { Arguments = [.. test.Arguments, .. test.Arguments] };
        foreach (var invalid in new[]
        {
            suite with { Name = "bad name" }, suite with { Version = -1 },
            suite with { Cases = default }, suite with { Cases = [] },
            suite with { Cases = [duplicate] },
            suite with { Cases = [test with { Expected = "unknown" }] },
            suite with { Cases = [.. Enumerable.Repeat(test, 33)] }
        })
            Assert.Throws<ArgumentException>(invalid.Validate);
        var draft = PolicyDraft.Create(_case.State, [_case.Unassign], []);
        var result = suite.Check(draft.Before, draft.After);
        Assert.False(result.Passed);
        Assert.Equal("Deny", Assert.Single(result.Results).After);
        Assert.Equal("Allow", Assert.Single(result.Results).Before);
        foreach (var ticks in new[] { -1, 0, 1 })
        {
            var edit = _case.Unassign with
            {
                Enabled = true,
                Assignment = _case.Member with { Expires = _case.State.AsOf.AddTicks(ticks) }
            };
            Assert.Throws<ConflictException>(() => edit.Apply(_case.State));
        }
        Assert.Throws<ArgumentException>(() =>
            PolicyDraft.Create(_case.State, [_case.Review, _case.Review], []));
    }

    private string Decision(DirectorySnapshot state) =>
        state.Evaluate(_case.Agent, _case.Name, _case.Arguments).Result;

    private readonly PolicyScenario _case = new();
}
