using System.Text.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class PolicyStorageContractTests
{
    [Fact]
    public void StoredPolicyPointsPreserveCompactIdentifiersAndRestrictions()
    {
        var scenario = new PolicyScenario();
        var original = scenario.Workspace().Capture(scenario.Revoke);
        var json = PolicyJson.Serialize(original);
        var encoded = JsonElement.Parse(json);
        Assert.Equal(original.Registration!.Value, encoded.GetProperty("Registration").GetString());
        Assert.Equal(original.Version!.Value, encoded.GetProperty("Version").GetString());
        Assert.Equal(original.Controls!.Value, encoded.GetProperty("Controls").GetString());
        var restored = PolicyJson.Deserialize<PolicyPoint>(json);
        Assert.True(original.Matches(restored));
        Assert.Equal("Open", Assert.Single(Assert.Single(restored.Edit.Rules).Values));
        Assert.Equal(original.Edit.Origin, restored.Edit.Origin);
        Assert.Equal("""["title","state"]""", PolicyJson.Encode([new("title"), new("state")]));
    }

    [Fact]
    public void AuditIdentifiersKeepTheirDistinctHistoricalFormats()
    {
        var id = Guid.NewGuid();
        var draft = PolicyJson.Serialize(new DraftId(id));
        var approval = PolicyJson.Serialize(new ApprovalId(id));
        Assert.Equal(id.ToString("D"), JsonElement.Parse(draft).GetString());
        Assert.Equal(id.ToString("N"), JsonElement.Parse(approval).GetString());
        Assert.Equal(id, PolicyJson.Deserialize<DraftId>(draft).Value);
        Assert.Equal(id, PolicyJson.Deserialize<ApprovalId>(approval).Value);
        Assert.Throws<FormatException>(() => PolicyJson.Deserialize<ApprovalId>(draft));
        Assert.Throws<JsonException>(() => PolicyJson.Deserialize<PolicyPoint>("null"));
    }

    [Fact]
    public void LegacyEmptyLiteralRemainsRestrictedAfterReadingAndRewriting()
    {
        const string legacy = """{"Name":{"Value":"status"},"Values":["",""]}""";
        var restored = PolicyJson.Deserialize<ParameterRule>(legacy);
        Assert.Equal("", Assert.Single(restored.Values));
        Assert.False(restored.Allows(new(new("status"), "Open", TypeCode.String)));
        var roundTrip = PolicyJson.Deserialize<ParameterRule>(PolicyJson.Serialize(restored));
        Assert.Equal("", Assert.Single(roundTrip.Values));
        Assert.Throws<JsonException>(() =>
            PolicyJson.Deserialize<ParameterRule>("""{"Name":null,"Values":[]}"""));
    }
}
