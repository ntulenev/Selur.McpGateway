using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class DirectoryReaderTests
{
    [Fact]
    public void StoredWriteBindingsRequireReviewEvenWhenTheToolFlagIsUnset()
    {
        var tx = _storage.ExpectTransaction();
        _rows.Snapshot(tx, imported: true);
        var actor = new SystemOperator();
        var registry = new Registry(new RegistryWriter(_storage, actor, _clock), _storage, actor, _clock);
        var state = registry.Read();
        var tool = Assert.Single(state.Tools);
        Assert.True(tool.MandatoryReview && tool.Review);
        Assert.Equal("binding", Assert.Single(state.Services).BindingId);
        Assert.Equal(new Usage("bot", 20, 3), Assert.Single(state.Budgets));
        Assert.Equal(new Usage("jira", 5, 1), Assert.Single(state.Capacity));
        var grant = Assert.Single(state.Grants);
        Assert.Equal(_clock.Now.AddHours(1), grant.Expires);
        Assert.Equal("Open", Assert.Single(Assert.Single(grant.Rules).Values));
        Assert.Equal("source__move", grant.Origin);
        tx.Verify();
    }

    [Fact]
    public void AccessReviewKeepsUnattributedCallsSeparateFromPerVersionUsage()
    {
        var tx = _storage.ExpectTransaction();
        _rows.Snapshot(tx);
        tx.Rows("attribution_coverage", new { since = _clock.Now.AddDays(-30).ToUnixTimeMilliseconds() });
        var latest = _clock.Now.AddDays(-1);
        var version = _rows.Case.Grant.Version!;
        tx.Rows("GROUP BY version", new { version = version.Value, total = 4L, latest = latest.ToString("O") },
            new { version = (string?)null, total = 2L, latest = latest.ToString("O") });
        var report = new AccessReportReader(_clock, _storage).AccessReview(7);
        Assert.False(report.Complete);
        Assert.True(report.HasUnattributed);
        Assert.Equal(new AccessUse(4, latest), report.Entries.Single(e => e.Version == version).Usage);
        Assert.Equal(new AccessUse(0, null), report.Entries.Single(e => e.Kind == "Assignment").Usage);
        Assert.Equal(new object?[] { _clock.Now.AddDays(-7).ToString("O"), _clock.Now.ToString("O") },
            tx.Queries[^1].Values);
        tx.Verify();
        var evidence = new ReviewEvidence(new(Guid.NewGuid()), report, null, ["backup"]);
        var changes = _storage.ExpectTransaction();
        changes.Rows("FROM changes", new
        {
            at = _clock.Now.ToString("O"),
            actor = "alice",
            action = "Review",
            target = "bot",
            review_evidence = PolicyJson.Serialize(evidence)
        });
        var review = Assert.Single(new AccessReportReader(_clock, _storage).Changes()).Review;
        Assert.Equal(evidence.DraftId, review!.DraftId);
        Assert.Equal("backup", Assert.Single(review.Alternatives));
        changes.Verify();
    }

    private readonly DirectoryRows _rows = new();
    private readonly TestClock _clock = new();
    private readonly ScriptedDatabase _storage = new();
}
