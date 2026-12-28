using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class PolicyBoundaryTests
{
    [Fact]
    public void BackgroundOperatorsHaveNoNamedRegistration()
    {
        ICurrentOperator actor = new SystemOperator();
        Assert.Null(actor.Registration);
        Assert.Equal("@system", actor.Name);
    }

    [Theory]
    [InlineData("bad name")]
    [InlineData("name\n")]
    public void InvalidNamesAndCredentialsFailBeforeTheyCanEnterPolicy(string value)
    {
        Assert.Throws<ArgumentException>(() => new AgentId(value));
        Assert.Throws<ArgumentException>(() => new SourceId(value));
        Assert.Throws<ArgumentException>(() => new ProjectId(value));
        Assert.Throws<ArgumentException>(() => new RoleId(value));
        Assert.Throws<ArgumentException>(() => new ToolName(value));
        Assert.Throws<ArgumentException>(() => new ServiceKey(value));
    }

    [Fact]
    public void ApplyingCurrentSettingsDoesNotReplaceVersionedObjects()
    {
        var state = _case.State;
        var membership = _case.Unassign with { Enabled = true };
        Assert.Same(state, membership.Apply(state).Directory);
        Assert.Same(state, (_case.Review with { Enabled = false }).Apply(state).Directory);
        var removed = _case.Revoke.Apply(state).Directory;
        Assert.Same(removed, _case.Revoke.Apply(removed).Directory);
        Assert.Throws<ConflictException>(() => membership.Apply(state with { Agents = [] }));
        Assert.Throws<ConflictException>(() =>
            (membership with { Tool = _case.Tool.Id }).Apply(state));
    }

    [Fact]
    public void RemappingTwoSourcesCannotSilentlyOverwriteOneLocalPermission()
    {
        var template = RoleTemplate.Export(_case.State, _case.Role, [_case.Name]);
        var rule = Assert.Single(template.Grants);
        var duplicate = template with { Grants = [rule, rule with { Tool = "other__move" }] };
        Assert.Throws<ConflictException>(() => duplicate.Import(_case.State, _case.Role,
            [new("jira", "jira"), new("other", "jira")], [_case.Name]));
        var unqualified = template with { Grants = [rule with { Tool = "move" }] };
        Assert.Throws<ArgumentException>(() => unqualified.Import(_case.State, _case.Role,
            [new("jira", "jira")], ["move"]));
    }

    [Fact]
    public void ChangingOutputProjectionInvalidatesPinnedGrantsAndTemplates()
    {
        var tool = _case.Tool with { Projection = [new("title")] };
        var grant = new Grant(_case.Role, tool, _case.Grant.Rules);
        var workspace = _case.Workspace(_case.State with { Tools = [tool], Grants = [grant] });
        var baseline = RoleBaseline.Pin(workspace, "core", 1, _case.Role, "alice");
        Assert.Empty(baseline.Compare(workspace));
        var entry = Assert.Single(baseline.Entries);
        Assert.Equal("title", Assert.Single(entry.Contract.Projection));
        var change = Assert.Single(baseline.Compare(_case.Workspace()));
        Assert.Equal("Incompatible", change.Kind);
        Assert.False(change.CanCorrect);
        Assert.Throws<ConflictException>(() =>
            entry.Contract.Resolve(_case.Role, _case.Tool, _case.State.AsOf));
    }

    private readonly PolicyScenario _case = new();
}
