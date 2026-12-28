using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class AccessTests
{
    [Theory]
    [InlineData("CORE", "Done", true)]
    [InlineData("OTHER", "Done", false)]
    [InlineData("core", "Done", false)]
    [InlineData("CORE", "Closed", false)]
    public void ChecksExactScopeAndValues(string project, string status, bool allowed)
    {
        var policy = CreateGrant();
        Assert.Equal(allowed, policy.Allows(_assignment,
            [new(_project, project, TypeCode.String), new(_status, status, TypeCode.String)]));
    }

    [Fact]
    public void RejectsMissingUnexpectedAndDuplicateFields()
    {
        var policy = CreateGrant();
        var project = new Argument(_project, "CORE", TypeCode.String);
        var status = new Argument(_status, "Done", TypeCode.String);
        Assert.False(policy.Allows(_assignment, [status]));
        Assert.False(policy.Allows(_assignment, [project]));
        Assert.False(policy.Allows(_assignment, [project, status, status]));
        Assert.False(policy.Allows(_assignment, [project, status, new(new("other"), "x", TypeCode.String)]));
        Assert.False(policy.Allows(_assignment, [project, status with { Kind = TypeCode.Boolean }]));
        Assert.False(policy.VisibleTo(_assignment with { Role = new("reporting") }));
        Assert.False(policy.VisibleTo(_assignment with { Project = new("global") }));
    }

    [Fact]
    public void GrantsSnapshotRulesAndRequireDeclaredFields()
    {
        var tool = CreateGrant().Tool;
        ParameterRule[] rules = [new(_status, ["Done"])];
        var grant = new Grant(_assignment.Role, tool, rules);
        rules[0] = new(_status, []);
        Assert.Equal("Done", Assert.Single(Assert.Single(grant.Rules).Values));
        Assert.Throws<ArgumentException>(() => new Grant(_assignment.Role, tool, []));
        Assert.Throws<ArgumentException>(() => new Grant(_assignment.Role, tool, [.. rules, new(_project, [])]));
        Assert.Throws<ArgumentException>(() => new Grant(_assignment.Role, tool, [.. rules, new(new("x"), [])]));
    }

    [Fact]
    public void UnscopedToolsRequireExplicitGlobalMembership()
    {
        var tool = new ToolDefinition(new(new("clock"), new("now")), "", "{}", [], []);
        var grant = new Grant(_assignment.Role, tool, []);
        Assert.False(grant.VisibleTo(_assignment));
        Assert.True(grant.Allows(_assignment with { Project = new("global") }, []));
    }

    [Theory]
    [InlineData("http://gateway.example/mcp")]
    [InlineData("https://user:token@gateway.example/mcp")]
    [InlineData("https://gateway.example/mcp?token=secret")]
    [InlineData("file:///data")]
    public void RefusesUnsafeDestinations(string url) =>
        Assert.Throws<ArgumentException>(() => new ServiceEndpoint(new Uri(url)));

    [Fact]
    public void ScalarTypesAndConstraintsAreEnforced()
    {
        var tool = new ToolDefinition(new(new("jira"), new("check")), "",
            """{"properties":{"flag":{"type":"boolean"},"count":{"type":"integer","minimum":1}}}""",
            [new("flag"), new("count")], []);
        var grant = new Grant(_assignment.Role, tool, [new(new("flag"), []), new(new("count"), [])]);
        var global = _assignment with { Project = new("global") };
        Assert.False(grant.Allows(global, [new(new("flag"), "true", TypeCode.String)]));
        Assert.True(grant.Allows(global, [new(new("flag"), "true", TypeCode.Boolean)]));
        Assert.False(grant.Allows(global, [new(new("count"), "0", TypeCode.Decimal)]));
        Assert.False(grant.Allows(global, [new(new("count"), "1.000000000000000000000000000001", TypeCode.Decimal)]));
        Assert.False((tool with { Schema = """{"properties":{"arg":{"type":"array"}}}""" }).Supported);
    }

    [Fact]
    public void ExplainsSplitGrantsAndExpiryWithoutCombiningThem()
    {
        var grant = CreateGrant();
        var other = new Grant(new("support"), grant.Tool, [new(_status, ["Closed"])]);
        var member = _assignment with { Role = other.Role, Project = new("OTHER") };
        var state = new DirectorySnapshot([member.Agent], [], [grant.Tool], [_assignment, member], [other, grant]);
        string Explain(DirectorySnapshot snapshot, string project, string status)
        {
            return snapshot.Evaluate(member.Agent, grant.Tool.Id.Qualified,
                [new(_project, project, TypeCode.String), new(_status, status, TypeCode.String)]).Reason;
        }

        Assert.Equal("No complete grant", Explain(state, "CORE", "Closed"));
        Assert.Equal("Complete grant", Explain(state, "CORE", "Done"));
        Assert.Equal("Project mismatch", Explain(state, "NEW", "Done"));
        Assert.Equal("Value outside grant", Explain(state, "CORE", "Later"));
        Assert.Equal("Agent suspended", Explain(state with { Suspended = [member.Agent] }, "CORE", "Done"));
        Assert.Equal("Access expired", Explain(state with { Assignments = [member with { Expires = state.AsOf }] }, "OTHER", "Closed"));
        Assert.Equal("Invalid input", state.Evaluate(member.Agent, grant.Tool.Id.Qualified, []).Reason);
    }

    private static Grant CreateGrant() => new(_assignment.Role,
        new(new(new("jira"), new("update")), "",
            """{"properties":{"project":{"type":"string"},"status":{"type":"string"}}}""", [_project, _status], [_project, _status]),
        [new(_status, ["Done"])]);

    private static readonly ParameterName _status = new("status");
    private static readonly ParameterName _project = new("project");
    private static readonly Assignment _assignment = new(new("developer"), new("development"), new("CORE"));
}
