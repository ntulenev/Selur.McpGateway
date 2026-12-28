using System.Text.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class BackofficeContractTests
{
    [Theory]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("""{"nested":true}""")]
    public void NonScalarFieldsInvalidateTheEntirePreview(string input)
    {
        var fields = new Dictionary<string, JsonElement>
        {
            ["status"] = JsonElement.Parse("1"),
            ["extra"] = JsonElement.Parse(input)
        };
        Assert.True(AdminMapper.Arguments(fields).IsDefault);
    }

    [Fact]
    public void DirectoryPreservesSelectionNamesAndValidationRules()
    {
        var scenario = new PolicyScenario();
        var state = Serialize(AdminMapper.Directory(scenario.State));
        var service = state.GetProperty("services")[0];
        Assert.Equal("jira", service.GetProperty("source").GetString());
        Assert.Equal("https://issues.example.test/mcp", service.GetProperty("endpoint").GetString());
        var tool = state.GetProperty("tools")[0];
        Assert.Equal("move", tool.GetProperty("tool").GetString());
        Assert.Equal("status", tool.GetProperty("required")[0].GetString());
        Assert.Equal("string", tool.GetProperty("constraints")[0].GetProperty("type").GetString());
        Assert.Equal("Open", state.GetProperty("grants")[0].GetProperty("rules")[0]
            .GetProperty("values")[0].GetString());
    }

    [Fact]
    public void TemplateComparisonExposesFailedChecksAndOriginalReviewReferences()
    {
        var scenario = new PolicyScenario();
        var draft = new DraftId(Guid.NewGuid());
        var proposal = new ProposalReference(new(Guid.NewGuid()), 4) { Author = "alice" };
        var deadline = scenario.State.AsOf.AddHours(1);
        var report = AccessReport.Create(scenario.State, scenario.State.AsOf.AddDays(-7),
            scenario.State.AsOf, false, new Dictionary<PermissionVersion, AccessUse>());
        var result = new CaseResult("bot", scenario.Name, "Allow", "Allow", "Match", "Deny", "Revoked");
        var preview = new PolicyPreview(draft, ["Revoke"], ["reader"], [], deadline)
        {
            Proposal = proposal,
            Checks = [new("smoke", 2, true, [result])],
            Review = new(draft, report, deadline, ["reader via backup"])
        };
        var response = Serialize(TemplatePreviewResponse.From(new(["bot"], preview)));
        var comparison = response.GetProperty("comparison");
        var check = comparison.GetProperty("checks")[0];
        Assert.False(check.GetProperty("passed").GetBoolean());
        Assert.Equal("Revoked", check.GetProperty("results")[0].GetProperty("afterReason").GetString());
        Assert.Equal(proposal.Id.Value, comparison.GetProperty("proposal").GetProperty("id").GetGuid());
        Assert.Equal("alice", comparison.GetProperty("proposal").GetProperty("author").GetString());
        var review = comparison.GetProperty("review");
        Assert.Equal(draft.Value, review.GetProperty("draftId").GetGuid());
        Assert.Equal(deadline, review.GetProperty("until").GetDateTimeOffset());
        Assert.Equal("reader via backup", review.GetProperty("alternatives")[0].GetString());
    }

    private static JsonElement Serialize<T>(T response) =>
        JsonSerializer.SerializeToElement(response, JsonSerializerOptions.Web);
}
