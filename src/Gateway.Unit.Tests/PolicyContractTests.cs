using System.Text.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class PolicyContractTests
{
    [Fact]
    public void DirectoryPreservesConstraintsAndDraftEditsPreserveIntent()
    {
        var tool = _case.Tool with
        {
            Projection = [new("title")],
            Schema = """
                {"properties":{"status":{"type":"string","enum":["Open","Closed"],
                  "minLength":1,"maxLength":8}}}
                """
        };
        var snapshot = _case.State with
        {
            Suspended = [_case.Agent],
            Tools = [tool, tool with { Schema = "[]" }, tool with { Parameters = [] }]
        };
        var data = AdminMapper.Directory(snapshot);
        Assert.Equal("bot", Assert.Single(data.Suspended));
        Assert.Equal(_case.Service.Endpoint.Address.AbsoluteUri, Assert.Single(data.Services).Endpoint);
        var field = Assert.Single(data.Tools[0].Constraints);
        Assert.Equal(["Open", "Closed"], field.Choices!);
        Assert.Equal(1, field.MinimumLength);
        Assert.Equal(8, field.MaximumLength);
        Assert.Empty(data.Tools[1].Constraints);
        Assert.Empty(data.Tools[2].Constraints);
        var member = Assert.Single(data.Assignments);
        var grant = Assert.Single(data.Grants);
        var review = new ReviewRequest("jira", "move", true);
        var membership = new DraftEdit("assignment", true, member, null, null);
        var permission = new DraftEdit("grant", false, null, grant, null);
        var controls = new DraftEdit("review", true, null, null, review);
        Assert.Equal(_case.Unassign.Key, membership.ToEdit().Key);
        Assert.Equal(_case.Revoke.Key, permission.ToEdit().Key);
        Assert.False(permission.ToEdit().Enabled);
        Assert.Equal("Open", Assert.Single(Assert.Single(permission.ToEdit().Rules).Values));
        Assert.Equal(_case.Review.Key, controls.ToEdit().Key);
        Assert.Equal(new PolicyCondition(7, true), new PolicyConditionRequest(7, true).ToCondition());
        foreach (var invalid in new[]
        {
            controls with { Assignment = member }, controls with { Grant = grant },
            membership with { Grant = grant }, permission with { Review = review },
            permission with { Assignment = member }, membership with { Review = review },
            controls with { Enabled = false }, controls with { Kind = "unknown" },
            controls with { Review = review with { Projection = [] } },
            controls with { Review = null }, membership with { Assignment = null },
            permission with { Grant = null }
        })
            Assert.Throws<ArgumentException>(() => invalid.ToEdit());
        Assert.Throws<ArgumentException>(() => AdminMapper.Rules([null!]));
        Assert.Throws<ArgumentException>(() => AdminMapper.Rules([new("state", null!)]));
    }

    [Fact]
    public void SuitesRoundTripTypedArgumentsAndRejectAmbiguousInput()
    {
        var json = JsonElement.Parse("""{"status":"Open","count":1.0,"active":false}""");
        var sample = new CaseRequest("bot", _case.Name, json, "Allow");
        var request = new SuiteRequest("reports", 1, true, [sample]);
        var file = JsonSerializer.SerializeToElement(request, JsonSerializerOptions.Web);
        var suite = SuiteRequest.Read(file).ToSuite();
        var values = Assert.Single(suite.Cases).Arguments;
        Assert.Equal("1.0", values[1].Value);
        Assert.Equal(TypeCode.Boolean, values[2].Kind);
        Assert.True(JsonElement.DeepEquals(json, Assert.Single(SuiteRequest.From(suite).Cases).Arguments));
        Assert.Throws<ArgumentException>(() => (sample with { Tool = "invalid" }).ToCase());
        Assert.Throws<ArgumentException>(() =>
            (sample with { Arguments = JsonElement.Parse("1") }).ToCase());
        Assert.Throws<ArgumentException>(() => (request with { Cases = [null!] }).ToSuite());
        Assert.Throws<ArgumentException>(() =>
            (request with { Cases = [sample with { Agent = new string('x', 65536) }] }).ToSuite());
        foreach (var text in new[] { "{}", "null", """{"name":"a","name":"b"}""" })
            Assert.Throws<ArgumentException>(() => SuiteRequest.Read(JsonElement.Parse(text)));
    }

    [Fact]
    public void RoleFileRoundTripKeepsTheSchemaAndIndependentCopiesOfFieldValues()
    {
        var template = RoleTemplate.Export(_case.State, _case.Role, [_case.Name]);
        var file = RoleTemplateResponse.From(template);
        var request = new TemplateImport(JsonSerializer.SerializeToElement(file, JsonSerializerOptions.Web),
            "other", [new("jira", "local")], [_case.Name]);
        file.Grants[0].Rules[0].Values[0] = "Changed";
        Assert.Equal("Open", template.Grants[0].Rules[0].Values[0]);
        Assert.Equal("Open", request.Read().Grants[0].Rules[0].Values[0]);
        Assert.Equal(template.Grants[0].SchemaSha256, request.Read().Grants[0].SchemaSha256);
        Assert.Equal(new SourceMapping("jira", "local"), Assert.Single(request.Mappings()));
        Assert.Throws<ArgumentException>(() => (request with { Sources = [null!] }).Mappings());
        Assert.Throws<ArgumentException>(() =>
            (request with { Template = JsonElement.Parse("[]") }).Read());
    }

    private readonly PolicyScenario _case = new();
}
