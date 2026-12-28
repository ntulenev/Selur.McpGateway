using Moq;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class PolicyStoreTests
{
    [Fact]
    public void ConditionalGrantAndWithdrawalPreserveTheirHistoryAndSchemaChecks()
    {
        var store = Create();
        var condition = new PolicyCondition(7, true);
        store.Permit(_case.Grant, condition);
        Assert.Equal(("Grant", "reader/jira__move"), Assert.Single(_writer.Writes));
        var edit = Assert.Single(_writer.Edits);
        Assert.Equal(_case.Grant.Origin, edit.Origin);
        Assert.Equal("Open", Assert.Single(Assert.Single(edit.Rules).Values));
        Assert.True(edit.Enabled);
        Assert.Equal(_case.Tool.Schema, _writer.Direct!.Schema);
        Assert.Equal(condition, _writer.Direct.Condition);
        store.Deny(_case.Role, _case.Tool.Id, new(8, false));
        Assert.Equal(("Withdraw", "reader/jira__move"), _writer.Writes.Last());
        Assert.False(Assert.Single(_writer.Edits).Enabled);
        Assert.Equal(new PolicyCondition(8, false), _writer.Direct!.Condition);
        Assert.Null(_writer.Direct.Schema);
    }

    [Theory]
    [InlineData(true, "Assign", "Require approval")]
    [InlineData(false, "Revoke", "Disable approval")]
    public void RegistryKeepsAssignmentAndReviewIntentsDistinct(
        bool enabled, string membership, string review)
    {
        var store = Create();
        store.Assign(_case.Member, enabled, new(2, false));
        Assert.Equal((membership, "bot/global/reader"), Assert.Single(_writer.Writes));
        Assert.Equal(_case.Member, Assert.Single(_writer.Edits).Assignment);
        Assert.Equal(enabled, _writer.Edits[0].Enabled);
        store.Review(_case.Tool.Id, enabled);
        Assert.Equal((review, _case.Name), _writer.Writes.Last());
        Assert.True(_writer.Direct!.Projection.IsDefault);
        store.Review(_case.Tool.Id, enabled, [], new(3, false));
        Assert.Equal("Update approval and output settings", _writer.Writes.Last().Action);
        Assert.False(_writer.Direct!.Projection.IsDefault);
        Assert.Empty(_writer.Direct.Projection);
        Assert.Equal(new PolicyCondition(3, false), _writer.Direct.Condition);
    }

    [Fact]
    public void RequiredFailureStopsPublicationAndAdvisoryFailureRetainsPeerEvidence()
    {
        var store = Create();
        var draft = PolicyDraft.Create(_case.State, [_case.Revoke], []);
        var failed = _case.Suite().Check(draft.Before, draft.After);
        Assert.False(failed.Passed);
        Assert.Throws<ConflictException>(() => store.Publish(draft with
        {
            Preview = draft.Preview with { Checks = [failed] }
        }));
        Assert.Empty(_writer.Writes);
        var passed = _case.Suite("Deny").Check(draft.Before, draft.After);
        var proposal = new ProposalReference(new(Guid.NewGuid()), 4) { Author = "alice" };
        var report = AccessReport.Create(_case.State, _case.State.AsOf, _case.State.AsOf,
            false, new Dictionary<PermissionVersion, AccessUse>());
        var evidence = ReviewEvidence.Compare(draft, report, null);
        var preview = draft.Preview with
        {
            Checks = [passed, failed with { Name = "advisory", Required = false }],
            Proposal = proposal,
            Review = evidence
        };
        Assert.Equal(1, store.Publish(draft with { Preview = preview }));
        var write = Assert.Single(_writer.Writes);
        Assert.Equal("Publish policy", write.Action);
        Assert.Contains("smoke v2 pass | advisory v2 fail", write.Target);
        Assert.Contains($"proposal {proposal.Id.Value:N} v4 | submitted by alice", write.Target);
        Assert.Same(proposal, _writer.Proposal);
        Assert.Same(evidence, _writer.Review);
        Assert.Equal(_case.Revoke, Assert.Single(_writer.Edits));
    }

    private Registry Create() =>
        new(_writer, new Mock<IDatabase>(MockBehavior.Strict).Object, new SystemOperator(), new TestClock());

    private readonly RecordingWriter _writer = new();
    private readonly PolicyScenario _case = new();
}
