using Microsoft.Extensions.Options;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class ReviewQueueTests
{
    [Theory]
    [InlineData(true, "Approved")]
    [InlineData(false, "Rejected")]
    public void DecisionsRecordIdentityAndRevisionOnlyWhileStillWaiting(bool approve, string status)
    {
        var id = new ApprovalId(Guid.NewGuid());
        var tx = _storage.ExpectTransaction();
        tx.Revision();
        Reviews().Decide(id, approve, new("Verified"));
        Assert.Equal(new object?[] { status, "@system", "Verified", 0L, id.Value.ToString("N"), 7L },
            Assert.Single(tx.Writes).Values);
        tx.Verify(true);
        var stale = _storage.ExpectTransaction();
        stale.Revision();
        stale.Affected = _ => 0;
        Assert.Throws<ConflictException>(() => Reviews().Decide(id, approve, new("Verified")));
        stale.Verify();
    }

    [Fact]
    public void ReviewQueueOrdersWaitingItemsAndIncludesTheReminderBoundary()
    {
        var deadline = (long)OperatorAlerts.Reminder.TotalMilliseconds;
        static object Row(long expires, string state)
        {
            return new
            {
                id = Guid.NewGuid().ToString("N"),
                agent = "bot",
                tool = "jira__move",
                project = "global",
                fields = "status",
                expires,
                current_state = state,
                reviewer = "alice",
                reason = "Verified"
            };
        }

        var tx = _storage.ExpectTransaction();
        tx.Revision();
        tx.Rows("FROM approvals", Row(deadline + 1, "Waiting"), Row(deadline, "Waiting"),
            Row(1, "Approved"), Row(2, "Waiting"));
        var result = Reviews().Waiting(true);
        Assert.Equal(new[] { 2L, deadline }, result.Select(item => item.Expires.ToUnixTimeMilliseconds()));
        Assert.Equal(true, tx.Queries[^1].Values[2]);
        tx.Verify();
        var all = _storage.ExpectTransaction();
        all.Revision();
        all.Rows("FROM approvals", Row(1, "Expired"));
        Assert.Equal("Expired", Assert.Single(Reviews().Approvals()).Status);
        Assert.Equal(false, all.Queries[^1].Values[2]);
        all.Verify();
        var alerts = _storage.ExpectTransaction();
        alerts.Revision();
        alerts.Rows("FROM approvals", new { pending = 4L, expiring = 2L, open = 1L });
        Assert.Equal(new OperatorAlerts(4, 2, 1), Reviews().Alerts());
        Assert.Equal(new object?[] { 0L, 7L, deadline }, alerts.Queries[^1].Values);
        alerts.Verify();
    }

    [Theory]
    [InlineData(0, 2000)]
    [InlineData(1, 4000)]
    [InlineData(4, 32000)]
    public void LeasesScheduleExponentialRetriesBeforeReturningTheEvent(int attempts, long due)
    {
        var queue = Queue();
        var lease = _storage.ExpectTransaction();
        lease.Revision();
        lease.Rows("FROM notifications", new { id = "event", kind = "review.pending", reference = "ref", attempts });
        Assert.Equal(new OperatorNotification("event", "review.pending", "ref"), queue.Take());
        Assert.Equal(new object?[] { due, "event" }, Assert.Single(lease.Writes).Values);
        lease.Verify(true);
        var ack = _storage.ExpectTransaction();
        queue.Complete("event");
        Assert.Equal(new object?[] { "event", _options.Destination }, Assert.Single(ack.Writes).Values);
        ack.Verify(true);
    }

    [Fact]
    public void IdleQueueLeavesAttemptsUnchangedAndReportsDeliveryCounts()
    {
        var idle = _storage.ExpectTransaction();
        idle.Revision();
        idle.Rows("FROM notifications");
        Assert.Null(Queue().Take());
        Assert.Empty(idle.Writes);
        idle.Verify();
        var counts = _storage.ExpectTransaction();
        counts.Revision();
        counts.Rows("FROM notifications", new { scheduled = 5L, retrying = 2L, exhausted = 1L });
        Assert.Equal(new DeliveryStatus(true, 5, 2, 1), Queue().Status());
        Assert.Equal(new object?[] { _options.Destination, 0L, 7L, 5 }, counts.Queries[^1].Values);
        counts.Verify();
    }

    private ApprovalStore Reviews() => new(_storage, new TestClock(), new SystemOperator());
    private NotificationQueue Queue() => new(_storage, new TestClock(), Options.Create(_options));

    private readonly ScriptedDatabase _storage = new();
    private readonly NotificationOptions _options = new() { Endpoint = "https://example.test/events" };
}
