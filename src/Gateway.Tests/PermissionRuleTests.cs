using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Tests;

public sealed class PermissionRuleTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task RoleExportCanBeReadBackAsync(bool duplicate, bool legacy)
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        var values = duplicate ? new[] { "Done", "Done" } : new[] { "Done" };
        var grant = new
        {
            role = "reporting",
            source = "jira",
            tool = "transition",
            rules = new[] { new { name = "status", values } }
        };
        var put = await admin.PostAsJsonAsync("/api/grant", grant);
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        if (legacy)
        {
            using var connection = host.Resolve<IDatabase>().Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE grants SET rules=$rules
                WHERE role='reporting' AND source='jira' AND tool='transition'
                """;
            var parameter = command.Parameters.AddWithValue("$rules",
                """[{"Name":"status","Values":[""]}]""");
            Assert.Equal(1, command.ExecuteNonQuery());
            var stored = host.Admin.Read().Grants.Single(g => g.Tool.Id.Name.Value == "transition");
            Assert.Equal("", Assert.Single(Assert.Single(stored.Rules).Values));
            parameter.Value = """[{"Name":"status","Values":["Done","Done"]}]""";
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        var selection = new { role = "reporting", tools = new[] { "jira__transition" } };
        var file = await admin.PostAsJsonAsync("/api/role-templates/export", selection);
        var template = await file.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        var body = new { template, role = "destination", sources = new[] { new { from = "jira", to = "jira" } }, selected = selection.tools };
        var import = await admin.PostAsJsonAsync("/api/role-templates/import", body);
        Assert.Equal(HttpStatusCode.OK, import.StatusCode);
        var field = template.GetProperty("grants")[0].GetProperty("rules")[0];
        Assert.Equal(1, field.GetProperty("values").GetArrayLength());
    }

    [Fact]
    public async Task DraftReviewDistinguishesLiteralFromListAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        var editor = host.Resolve<IPolicyEditor>();
        var state = host.Admin.Read();
        PolicyPreview Stage(params string[] values)
        {
            var change = new PolicyEdit(null, new(new("jira"), new("transition")), new("reporting"),
                [new(new("status"), [.. values])], null, true);
            return editor.Stage(state.Revision, [change]);
        }
        bool AllowsOpen(PolicyPreview draft)
        {
            return editor.Compare(draft.Id, new("reports"), "jira__transition",
                [new(new("project"), "CORE", TypeCode.String), new(new("status"), "Open", TypeCode.String)]).After.Binding.HasValue;
        }

        var literal = Stage("Open or Done");
        Assert.False(AllowsOpen(literal));
        var multiple = Stage("Open", "Done");
        Assert.True(AllowsOpen(multiple));
        Assert.Equal(literal.Impact.ToArray(), multiple.Impact.ToArray());
        Assert.Contains("""["Open or Done"]""", Assert.Single(literal.Changes));
        Assert.Contains("""["Open","Done"]""", Assert.Single(multiple.Changes));
        var exact = Assert.Single(Stage("any scalar").Changes);
        Assert.NotEqual(exact, Assert.Single(Stage().Changes));
    }

    [Fact]
    public async Task ConsistentEmptyStringRuleAsync()
    {
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.RegisterAsync(jira);
        using var admin = host.Client(host.OperatorToken);
        var values = new[] { "" };
        var grant = new
        {
            role = "reporting",
            source = "jira",
            tool = "transition",
            rules = new[] { new { name = "status", values } }
        };
        var put = await admin.PostAsJsonAsync("/api/grant", grant);
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        host.Admin.Allow(new("reporting"), new(new("jira"), new("transition")), [new(new("status"), ["Done"])]);
        var role = host.Resolve<IPolicyEditor>().Export(new("reporting"), ["jira__transition"]);
        var item = Assert.Single(role.Grants);
        var template = role with { Grants = [item with { Rules = [new("status", [""])] }] };
        var body = new { template, role = "destination", sources = new[] { new { from = "jira", to = "jira" } }, selected = new[] { "jira__transition" } };
        var import = await admin.PostAsJsonAsync("/api/role-templates/import", body);
        Assert.Equal(put.StatusCode, import.StatusCode);
        Assert.DoesNotContain(host.Admin.Read().Grants, g => g.Role.Value == "destination");
    }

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

    [Fact]
    public async Task IncompatibleStoredGrantsStayClosedUntilExplicitlyRepairedAsync()
    {
        await using var jira = new SyntheticService("jira");
        jira.ReadSchema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new { project = new { type = "string" }, count = new { type = "integer" } },
            required = new[] { "project", "count" }
        });
        await jira.StartAsync();
        await using var host = new GatewayHost();
        await host.StartAsync();
        await host.Catalog.ConnectAsync(new(new("jira"), new(jira.Endpoint)), new(jira.Key), default);
        host.Accounts.Create(new("reports"));
        host.Admin.Assign(new(new("reports"), new("reporting"), new("CORE")), true);
        using var admin = host.Client(host.OperatorToken);
        var grant = new
        {
            role = "reporting",
            source = "jira",
            tool = "read",
            rules = new[] { new { name = "count", values = new[] { "1" } } }
        };
        var revision = host.Admin.Read().Revision;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/grant", grant)).StatusCode);
        var edits = new[] { new { kind = "grant", enabled = true, grant } };
        var draft = await admin.PostAsJsonAsync("/api/drafts", new { revision, edits });
        Assert.Equal(HttpStatusCode.BadRequest, draft.StatusCode);
        Assert.Equal(revision, host.Admin.Read().Revision);
        var valid = grant with { rules = new[] { new { name = "count", values = Array.Empty<string>() } } };
        (await admin.PostAsJsonAsync("/api/grant", valid)).EnsureSuccessStatusCode();
        using (var connection = host.Resolve<IDatabase>().Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                UPDATE grants SET rules='[{"Name":"count","Values":["1"]}]' WHERE tool='read'
                """;
            Assert.Equal(1, command.ExecuteNonQuery());
        }
        var state = host.Admin.Read();
        Assert.Empty(state.Effective(new("reports")));
        Assert.True(Assert.Single(state.Grants).Incompatible);
        var response = await admin.GetFromJsonAsync<DirectoryResponse>("/api/state");
        Assert.True(Assert.Single(response!.Grants).Incompatible);
        var read = response.Tools.Single(t => t.Tool == "read");
        Assert.Equal("integer", read.Constraints.Single(f => f.Name == "count").Type);
        (await admin.PostAsJsonAsync("/api/grant", valid)).EnsureSuccessStatusCode();
        Assert.Single(host.Admin.Read().Effective(new("reports")));
    }
}
