using System.Text.Json;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class PermissionRuleTests
{
    [Fact]
    public void NormalizesOrdinalDuplicatesOnly()
    {
        var name = new ParameterName("state");
        var rule = new ParameterRule(name, ["Open", "Open", "open", " ", " Open "]);
        Assert.Equal(["Open", "open", " ", " Open "], rule.Values.ToArray());
        Assert.Throws<ArgumentException>(() => new ParameterRule(name, [""]));
        Assert.Throws<ArgumentException>(() => new ParameterRule(name, default));
    }

    [Fact]
    public void EquivalentRulesHaveNoImpact()
    {
        var agent = new AgentId("reports");
        var role = new RoleId("reader");
        var status = new ParameterName("status");
        var field = new ParameterRule(status, ["Done", "Open"]);
        var tool = new ToolDefinition(new(new("jira"), new("move")), "Move",
            """{"type":"object","properties":{"status":{"type":"string"}},"required":["status"]}""",
            [status], [status]);
        var old = new Grant(role, tool, [field]);
        var state = new DirectorySnapshot([agent], [], [tool],
            [new(agent, role, new("global"))], [old]);
        var change = new PolicyEdit(null, tool.Id, role, [new(status, ["Open", "Done"])], null, true);
        Assert.Throws<ConflictException>(() => PolicyDraft.Create(state, [change], []));
        var unused = new PolicyEdit(new(agent, new("unused"), new("global")), null, null, [], null, true);
        var draft = PolicyDraft.Create(state, [change, unused], []);
        Assert.Equal(unused, Assert.Single(draft.Edits));
        Assert.Single(draft.Inverse);
        Assert.Same(old, Assert.Single(draft.After.Grants));
        Assert.True(ParameterRule.Covers(change.Rules, old.Rules));
        Assert.True(ParameterRule.Covers(old.Rules, change.Rules));
        foreach (var value in new[] { "Open", "Done", "Other" })
        {
            Argument[] args = [new(status, value, TypeCode.String)];
            Assert.Equal(state.Evaluate(agent, tool.Id.Qualified, [.. args]).Result,
                draft.After.Evaluate(agent, tool.Id.Qualified, [.. args]).Result);
        }
        Assert.Empty(draft.Preview.Impact);
    }

    [Theory]
    [InlineData("number")]
    [InlineData("integer")]
    [InlineData("boolean")]
    public void NonStringFieldsRequireExplicitUnrestrictedRules(string type)
    {
        var flag = new ParameterName("count");
        var schema = JsonSerializer.Serialize(new { properties = new { count = new { type } } });
        var tool = new ToolDefinition(new(new("jira"), new("items")), "", schema, [flag], []);
        var role = new RoleId("dev");
        Assert.Throws<ArgumentException>(() => new Grant(role, tool, [new(flag, ["1"])]));
        Assert.False(new Grant(role, tool, [new(flag, [])]).Incompatible);
    }

    [Fact]
    public void EveryLiteralMustSatisfyTheStringConstraints()
    {
        var name = new ParameterName("choice");
        const string schema = """
            {"properties":{"choice":{"type":"string","enum":["A","AB","ABC"],"minLength":2,"maxLength":2}}}
            """;
        var tool = new ToolDefinition(new(new("jira"), new("select")), "", schema, [name], [name]);
        var role = new RoleId("dev");
        foreach (var value in new[] { "A", "ABC", "XY", "ab" })
            Assert.Throws<ArgumentException>(() => new Grant(role, tool, [new(name, ["AB", value])]));
        Assert.False(new Grant(role, tool, [new(name, ["AB"])]).Incompatible);
    }
}
