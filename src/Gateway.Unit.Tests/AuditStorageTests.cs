using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class AuditStorageTests
{
    [Theory]
    [InlineData("changed", "Denied", "Policy changed or expired")]
    [InlineData("expired", "Denied", "Policy changed or expired")]
    [InlineData("busy", "Limited", "Service capacity")]
    [InlineData("quota", "Limited", "Agent quota")]
    [InlineData("Rejected", "Denied", "Review rejected")]
    [InlineData("Waiting", "Awaiting review", "Awaiting review")]
    public void RefusedReservationsPersistEvidenceWithoutOpeningLookupWindows(
        string condition, string outcome, string reason)
    {
        var tx = _storage.ExpectTransaction();
        tx.Revision(condition == "changed" ? 8 : 7);
        if (condition == "busy")
            tx.Rows("capacity", new { busy = 1 });
        if (condition is "quota" or "Rejected" or "Waiting")
        {
            tx.Rows("capacity");
            if (condition == "quota")
                tx.Rows("min(started)", new { earliest = _clock.Now.AddSeconds(-58.3).ToString("O") });
            else
            {
                tx.Rows("min(started)");
                tx.Rows("FROM approvals", new { id = "previous", status = condition });
            }
        }
        var deadline = condition == "expired" ? _clock.Now : _clock.Now.AddMinutes(2);
        var blocked = Trail().Reserve(Entry(), Intent() with { Deadline = deadline });
        Assert.NotNull(blocked);
        if (condition == "quota")
            Assert.Contains("Retry in 2 seconds", blocked);
        if (condition == "Waiting")
            Assert.Contains("previous", blocked);
        var insert = Assert.Single(tx.Writes);
        Assert.Contains("INSERT INTO calls", insert.Sql);
        Assert.Equal(false, insert.Values[4]);
        Assert.Equal(outcome, insert.Values[5]);
        Assert.Equal(reason, insert.Values[^1]);
        Assert.Equal(condition is "Waiting" or "Rejected" ? "previous" : null, insert.Values[8]);
        tx.Verify(true);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(20, 10)]
    public void PendingApprovalIsBoundToTheCallAndEarlierDeadline(int minutes, int expected)
    {
        var tx = Review();
        tx.Rows("FROM approvals");
        var entry = Entry();
        var blocked = Trail().Reserve(entry, Intent() with { Deadline = _clock.Now.AddMinutes(minutes) });
        Assert.Contains(entry.Correlation, blocked);
        var approval = tx.Writes[0];
        Assert.Contains("INSERT INTO approvals", approval.Sql);
        Assert.Equal(new object?[] { entry.Correlation, "fingerprint", "bot", "jira__move",
            "global", "status", 7L, _clock.Now.AddMinutes(expected).ToUnixTimeMilliseconds() }, approval.Values);
        Assert.Equal(entry.Correlation, tx.Writes[1].Values[8]);
        tx.Verify(true);
    }

    [Fact]
    public void ApprovedReservationConsumesTheMatchAndScopesTheLookupToThisDispatch()
    {
        var tx = Review();
        tx.Rows("FROM approvals", new { id = "approved", status = "Approved" });
        var entry = Entry();
        Assert.Null(Trail().Reserve(entry, Intent()));
        Assert.Collection(tx.Writes,
            consume =>
            {
                Assert.Contains("Consumed", consume.Sql);
                Assert.Equal(new object?[] { entry.Correlation, "approved" }, consume.Values);
            },
            record =>
            {
                Assert.Equal(true, record.Values[4]);
                Assert.Equal("approved", record.Values[8]);
            },
            lookup => Assert.Equal(new object?[] { "jira", _clock.Now.AddHours(24).ToUnixTimeMilliseconds(),
                entry.Correlation }, lookup.Values));
        tx.Verify(true);
    }

    [Fact]
    public void CallsWithoutReviewNeedNeitherApprovalNorLookup()
    {
        var tx = Review();
        Assert.Null(Trail().Reserve(Entry(), new(7, null, "global", null, "")));
        Assert.Null(Assert.Single(tx.Writes).Values[8]);
        tx.Verify(true);
    }

    [Fact]
    public void FinishingRequiresExactlyOnePendingRecord()
    {
        var trail = Trail();
        var entry = Entry();
        var start = _storage.ExpectTransaction();
        trail.Append(entry);
        Assert.Equal(entry.Correlation, Assert.Single(start.Writes).Values[7]);
        start.Verify(true);
        var finish = _storage.ExpectTransaction();
        trail.Finish(entry.Correlation, "Succeeded", TimeSpan.FromTicks(123));
        Assert.Equal(new object?[] { entry.Correlation, "Succeeded", 123L }, Assert.Single(finish.Writes).Values);
        finish.Verify(true);
        var stale = _storage.ExpectTransaction();
        stale.Affected = _ => 0;
        Assert.Throws<InvalidOperationException>(() => trail.Finish(entry.Correlation, "Failed", TimeSpan.Zero));
        stale.Verify();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void PurgeAdvancesAttributionOnlyWhenCallsWereRemoved(int count)
    {
        var tx = _storage.ExpectTransaction();
        tx.Affected = sql => sql.Contains("DELETE FROM calls") ? count : 1;
        var cutoff = _clock.Now.AddDays(-7).ToOffset(TimeSpan.FromHours(2));
        Assert.Equal(count, Trail().Purge(cutoff));
        Assert.Equal(cutoff.ToUniversalTime().ToString("O"), tx.Writes[0].Values[0]);
        Assert.Contains("unresolved", tx.Writes[0].Sql);
        Assert.Equal(count > 0, tx.Writes.Any(w => w.Sql.Contains("attribution_coverage")));
        Assert.Contains("DELETE FROM approvals", tx.Writes[^2].Sql);
        Assert.Contains("DELETE FROM changes", tx.Writes[^1].Sql);
        tx.Verify(true);
    }

    [Theory]
    [InlineData("Still unknown", 1)]
    [InlineData("Not applied", 2)]
    public void FindingsResolveOnlyConclusiveOutcomes(string outcome, int writes)
    {
        var tx = _storage.ExpectTransaction();
        Trail().RecordFinding("trace", new(outcome), new("CASE-42"));
        Assert.Equal(writes, tx.Writes.Count);
        Assert.Equal(new object?[] { "trace", _clock.Now.ToString("O"), "@system", outcome, "CASE-42" },
            tx.Writes[0].Values);
        tx.Verify(true);
        var closed = _storage.ExpectTransaction();
        closed.Affected = _ => 0;
        Assert.Throws<ConflictException>(() => Trail().RecordFinding("trace", new(outcome), new("CASE-42")));
        closed.Verify();
    }

    [Fact]
    public void SearchesRestoreLegacyIdentifiersAndConvertDurationsToMilliseconds()
    {
        var trail = Trail();
        Assert.Throws<ArgumentException>(() => trail.Search(null, new string('x', 129)));
        var search = _storage.ExpectTransaction();
        search.Rows("FROM calls", new
        {
            started = _clock.Now.ToString("O"),
            agent = "bot",
            source = DBNull.Value,
            allowed = 0L,
            outcome = "Denied",
            duration = 10L,
            id = 12L,
            correlation = DBNull.Value
        });
        var legacy = Assert.Single(trail.Search(14, " bot ", true));
        Assert.Equal("legacy-12", legacy.Correlation);
        Assert.Null(legacy.Tool);
        Assert.Equal(new object?[] { 200, 14L, "bot", true }, search.Queries[0].Values);
        search.Verify();
        var history = _storage.ExpectTransaction();
        history.Rows("FROM calls", new
        {
            started = _clock.Now.ToString("O"),
            agent = "bot",
            source = "jira",
            tool = "move",
            allowed = 1L,
            outcome = "Succeeded",
            duration = 50L,
            id = 13L,
            correlation = "trace"
        });
        Assert.Equal("jira__move", Assert.Single(trail.History()).Tool!.Qualified);
        history.Verify();
        var metrics = _storage.ExpectTransaction();
        metrics.Rows("GROUP BY source", new { source = "jira", total = 3L, failures = 1L, mean = 12500d });
        Assert.Equal(new ServiceMetric("jira", 3, 1, 1.25), Assert.Single(trail.Metrics()));
        metrics.Verify();
    }

    [Fact]
    public void TimelineRestoresPolicyVersionsApprovalAndFinding()
    {
        var tx = _storage.ExpectTransaction();
        var reference = Guid.NewGuid();
        var policy = Entry().Policy!;
        tx.Rows("FROM findings", new { at = "today", actor = "alice", result = "Applied", evidence = "CASE-42" });
        tx.Revision();
        tx.Rows("FROM calls", new
        {
            started = "now",
            agent = "bot",
            source = "jira",
            tool = "move",
            outcome = "Outcome unknown",
            reference = reference.ToString("N"),
            reviewer = "alice",
            decision = "Consumed",
            reason = "Verified",
            decided = 1L,
            dispatch = "dispatch",
            result = "Succeeded",
            investigate = 0L,
            lookup_until = 100L,
            policy_revision = 7L,
            policy_reason = "Granted",
            policy_role = "reader",
            assignment_version = policy.AssignmentVersion!.Value,
            grant_version = policy.GrantVersion!.Value,
            reservation = DBNull.Value
        });
        var trace = Trail().Timeline("trace");
        Assert.Equal(policy, trace.Policy);
        Assert.Equal(reference, trace.Reference!.Value);
        Assert.Equal("Verified", trace.Reason!.Value);
        Assert.Equal("CASE-42", Assert.Single(trace.Findings).Evidence.Value);
        Assert.Equal("jira__move", trace.Tool);
        tx.Verify();
    }

    [Fact]
    public void MissingTimelinesAndExpiredLookupsFailClosed()
    {
        var missing = _storage.ExpectTransaction();
        missing.Rows("findings");
        missing.Revision();
        missing.Rows("FROM calls");
        Assert.Throws<ConflictException>(() => Trail().Timeline("trace"));
        missing.Verify();
        var expired = _storage.ExpectTransaction();
        expired.Rows("binding_id");
        Assert.Throws<ConflictException>(() => Trail().LookupBinding("trace"));
        expired.Verify();
        var current = _storage.ExpectTransaction();
        current.Rows("binding_id", new { id = "current" });
        Assert.Equal("current", Trail().LookupBinding("trace"));
        Assert.Equal(new object?[] { "trace", _clock.Now.ToUnixTimeMilliseconds() }, current.Queries[0].Values);
        current.Verify();
    }

    private ScriptedTransaction Review()
    {
        var tx = _storage.ExpectTransaction();
        tx.Revision();
        tx.Rows("capacity");
        tx.Rows("min(started)");
        return tx;
    }

    private AuditTrail Trail() => new(_storage, _clock, new SystemOperator());

    private CallRecord Entry() => new(_clock.Now, _case.Agent, _case.Tool.Id, true, "Pending", TimeSpan.Zero)
    {
        Policy = new(7, "Granted", "reader", _case.Member.Version, _case.Grant.Version)
    };

    private static DispatchIntent Intent() => new(7, null, "global", "fingerprint", "status") { RetentionHours = 24 };

    private readonly ScriptedDatabase _storage = new();
    private readonly TestClock _clock = new();
    private readonly PolicyScenario _case = new();
}
