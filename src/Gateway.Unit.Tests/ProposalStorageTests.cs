using Moq;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class ProposalStorageTests
{
    [Fact]
    public void ReadingPrivateAndSubmittedProposalsRevalidatesTheOwnerAndPurgesExpiredPlans()
    {
        var store = Store();
        var mine = Begin();
        mine.Rows("WHERE owner", Row());
        var proposal = Assert.Single(store.Proposals());
        Assert.Equal(_id, proposal.Id);
        Assert.Equal("Private", proposal.Status);
        Assert.Equal(_owner, mine.Queries[^1].Values[0]);
        Assert.Equal(_clock.Now.AddDays(-30).ToUnixTimeMilliseconds(), mine.Writes[0].Values[0]);
        mine.Verify(true);
        var inbox = Begin();
        inbox.Rows("owner<>", Row(submitted: true));
        Assert.Equal(7, Assert.Single(store.Inbox()).Submission!.Revision);
        inbox.Verify(true);
        var revoked = _storage.ExpectTransaction();
        revoked.Rows("FROM operators");
        Assert.Throws<ConflictException>(() => store.Proposals());
        Assert.Empty(revoked.Writes);
        revoked.Verify();
    }

    [Fact]
    public void StaleAndFullProposalListsRejectSavesBeforeInserting()
    {
        var stale = Begin();
        stale.Revision(8);
        Assert.Throws<ConflictException>(() => Store().Save("revoke", Plan()));
        Assert.Single(stale.Writes);
        stale.Verify();
        var full = Begin();
        full.Revision();
        full.Rows("count(*)", new { count = 40L });
        Assert.Throws<ConflictException>(() => Store().Save("revoke", Plan()));
        Assert.Single(full.Writes);
        full.Verify();
    }

    [Fact]
    public void RenameAndDiscardUseTheObservedProposalVersion()
    {
        var tx = Begin();
        tx.Rows("WHERE owner", Row());
        tx.Rows("WHERE owner", Row(2, "new"));
        var result = Store().Rename(_id, 1, "new");
        Assert.Equal("new", result.Title);
        Assert.Equal(2, result.Version);
        Assert.Equal(new object?[] { _owner, _id.Value.ToString("N"), 2L }, tx.Queries[^1].Values);
        tx.Verify(true);
        var discard = Begin();
        discard.Rows("WHERE owner", Row(2, "new"));
        Store().Discard(_id, 2);
        Assert.Equal(_id.Value.ToString("N"), discard.Writes[^1].Values[0]);
        discard.Verify(true);
        var changed = Begin();
        changed.Rows("WHERE owner");
        Assert.Throws<ConflictException>(() => Store().Discard(_id, 1));
        changed.Verify();
    }

    [Theory]
    [InlineData(true, "withdraw", "Withdrawn")]
    [InlineData(false, "return", "Changes requested")]
    [InlineData(false, "decline", "Declined")]
    public void ReviewTransitionsRetainActorAndIncrementTheActivityVersion(
        bool owns, string action, string expected)
    {
        var tx = Begin();
        tx.Rows("status='Submitted'", Row(submitted: true));
        tx.Rows("SELECT owner", new { owner = owns ? _owner : new string('b', 32) });
        Store().Respond(_id, 1, action);
        Assert.Equal(expected, tx.Writes[1].Values[1]);
        Assert.Null(tx.Writes[1].Values[3]);
        Assert.Equal(new object?[] { _id.Value.ToString("N"), 2L, "alice", "alice", expected, 0L },
            tx.Writes[^1].Values);
        tx.Verify(true);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void SubmissionRequiresAnUnexpiredComparison(long milliseconds, bool accepted)
    {
        var tx = Begin();
        tx.Rows("WHERE owner", Row());
        tx.Revision();
        var submission = Evidence() with { Until = _clock.Now.AddMilliseconds(milliseconds) };
        if (accepted)
        {
            Store().Submit(_id, 1, submission);
            Assert.Equal("Submitted", tx.Writes[1].Values[1]);
            Assert.Equal(PolicyJson.Serialize(submission), tx.Writes[1].Values[3]);
        }
        else
            Assert.Throws<ConflictException>(() => Store().Submit(_id, 1, submission));
        tx.Verify(accepted);
    }

    [Fact]
    public void ConsumptionRequiresMatchingSubmissionEvidenceOrANonExpiredPrivatePlan()
    {
        var actor = Actor();
        var preview = new PolicyPreview(new(Guid.NewGuid()), [], [], [], _clock.Now.AddMinutes(2));
        using var tx = new ScriptedTransaction();
        tx.Rows("JOIN operators", Row(submitted: true));
        tx.Revision();
        var reference = new ProposalReference(_id, 1) { Author = "alice" };
        ProposalStore.Consume(tx, actor, reference, preview, _clock.Now);
        Assert.Equal(_id.Value.ToString("N"), Assert.Single(tx.Writes).Values[0]);
        using var mismatch = new ScriptedTransaction();
        mismatch.Rows("JOIN operators", Row(submitted: true));
        mismatch.Revision(8);
        Assert.Throws<ConflictException>(() => ProposalStore.Consume(mismatch, actor, reference, preview, _clock.Now));
        Assert.Empty(mismatch.Writes);
        using var expired = new ScriptedTransaction { Affected = _ => 0 };
        Assert.Throws<ConflictException>(() => ProposalStore.Consume(expired, actor,
            reference with { Author = null }, preview, _clock.Now));
    }

    [Fact]
    public void PublishingAnApprovedRequestRecordsAuthorAndReviewerSeparately()
    {
        var rows = new DirectoryRows();
        var reviewer = Mock.Of<ICurrentOperator>(op => op.Name == "bob" && op.Registration == new string('b', 32));
        var registry = new Registry(new RegistryWriter(_storage, reviewer, _clock), _storage, reviewer, _clock);
        var draft = PolicyDraft.Create(_case.State, [_case.Revoke], []);
        var reference = new ProposalReference(_id, 1) { Author = "alice" };
        var evidence = Evidence() with { Impact = [.. draft.Preview.Impact] };
        var tx = _storage.ExpectTransaction();
        rows.Workspace(tx);
        tx.Rows("FROM current_suites");
        tx.Rows("FROM approvals");
        tx.Revision();
        tx.Rows("JOIN operators", new
        {
            id = _id.Value.ToString("N"),
            version = 1L,
            title = "revoke",
            author = "alice",
            updated = 0L,
            plan = PolicyJson.Serialize(Plan()),
            status = "Submitted",
            submission = PolicyJson.Serialize(evidence)
        });
        tx.Revision();
        tx.Revision(8);
        rows.Workspace(tx, 8, false);
        Assert.Equal(8, registry.Publish(draft with { Preview = draft.Preview with { Proposal = reference } }));
        var log = Assert.Single(tx.Writes, w => w.Sql.Contains("INTO proposal_activity"));
        Assert.Equal(new object?[] { _id.Value.ToString("N"), 1L, "alice", "bob", 0L, 8L }, log.Values);
        tx.Verify(true);
    }

    [Fact]
    public void SaveRefusesToCommitIfTheNewPlanCannotBeReadBack()
    {
        var tx = Begin();
        tx.Revision();
        tx.Rows("count(*)", new { count = 0L });
        tx.Rows("WHERE owner");
        var plan = Plan();
        Assert.Throws<ConflictException>(() => Store().Save("remove", plan));
        var insert = Assert.Single(tx.Writes, w => w.Sql.Contains("INTO proposals"));
        Assert.Equal(_owner, insert.Values[1]);
        Assert.Equal(PolicyJson.Serialize(plan), insert.Values[^1]);
        tx.Verify();
    }

    private ScriptedTransaction Begin()
    {
        var tx = _storage.ExpectTransaction();
        tx.Rows("FROM operators", new { id = "alice" });
        return tx;
    }

    private ProposalPlan Plan() =>
        new(7, [_case.Workspace().Capture(_case.Revoke)], [_case.Revoke], "Draft", null, null);

    private Submission Evidence() => new(7, _clock.Now.AddMinutes(2), [], [], []);

    private object Row(long version = 1, string title = "revoke", bool submitted = false) => new
    {
        id = _id.Value.ToString("N"),
        version,
        title,
        author = "alice",
        updated = 0L,
        plan = PolicyJson.Serialize(Plan()),
        status = submitted ? "Submitted" : "Private",
        submission = submitted ? PolicyJson.Serialize(Evidence()) : null
    };

    private ICurrentOperator Actor() =>
        Mock.Of<ICurrentOperator>(op => op.Name == "alice" && op.Registration == _owner);

    private ProposalStore Store() => new(_storage, Actor(), _clock);

    private readonly string _owner = new('a', 32);
    private readonly ProposalId _id = new(Guid.NewGuid());
    private readonly TestClock _clock = new();
    private readonly PolicyScenario _case = new();
    private readonly ScriptedDatabase _storage = new();
}
