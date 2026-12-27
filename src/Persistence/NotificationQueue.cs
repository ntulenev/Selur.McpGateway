using Microsoft.Extensions.Options;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Schedules bounded deliveries in the database that owns the originating events.
/// </summary>
public sealed class NotificationQueue : INotificationQueue, IDeliveryMonitor
{
    /// <summary>
    /// Uses the destination fingerprint and the same clock as approvals.
    /// </summary>
    /// <param name="database">
    /// The shared gateway store.
    /// </param>
    /// <param name="clock">
    /// The UTC clock.
    /// </param>
    /// <param name="options">
    /// The receiver settings for this host.
    /// </param>
    public NotificationQueue(
        IDatabase database,
        TimeProvider clock,
        IOptions<NotificationOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _destination = options.Value.Destination;
    }

    /// <inheritdoc/>
    public OperatorNotification? Take()
    {
        if (_destination == null)
        {
            return null;
        }
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        var now = _clock.GetUtcNow();
        var ready = tx.Query($"""
            SELECT id,kind,reference,attempts FROM notifications n WHERE {ACTIONABLE}
            AND due<=$p1 AND attempts<$p3 ORDER BY due,rowid LIMIT 1
            """, r => (Message: new OperatorNotification(r.GetString(ID_COLUMN),
                r.GetString(KIND_COLUMN), r.GetString(REFERENCE_COLUMN)),
                Attempts: r.GetInt32(ATTEMPTS_COLUMN)), _destination,
            now.ToUnixTimeMilliseconds(), tx.Revision(), MAX_ATTEMPTS);
        if (ready.IsEmpty)
        {
            return null;
        }

        var (message, attempts) = ready[0];
        var retry = now.AddSeconds(INITIAL_DELAY_SECONDS << attempts);
        tx.Execute("UPDATE notifications SET attempts=attempts+1,due=$p0 WHERE id=$p1",
            retry.ToUnixTimeMilliseconds(), message.EventId);
        tx.Commit();
        return message;
    }

    /// <inheritdoc/>
    public void Complete(string eventId)
    {
        using var writer = _database.Writer.EnterScope();
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction();
        tx.Execute("DELETE FROM notifications WHERE id=$p0 AND destination=$p1",
            eventId, _destination);
        tx.Commit();
    }

    /// <inheritdoc/>
    public DeliveryStatus Status()
    {
        if (_destination == null)
        {
            return new(false, 0, 0, 0);
        }
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        return tx.Query($"""
            SELECT count(*) FILTER(WHERE attempts=0) AS scheduled,
                count(*) FILTER(WHERE attempts>0 AND attempts<$p3) AS retrying,
                count(*) FILTER(WHERE attempts>=$p3) AS exhausted
            FROM notifications n WHERE {ACTIONABLE}
            """, r => new DeliveryStatus(true, Convert.ToInt32(r["scheduled"]),
                Convert.ToInt32(r["retrying"]), Convert.ToInt32(r["exhausted"])),
            _destination, _clock.GetUtcNow().ToUnixTimeMilliseconds(),
            tx.Revision(), MAX_ATTEMPTS).Single();
    }

    private const int ID_COLUMN = 0;
    private const int KIND_COLUMN = 1;
    private const int REFERENCE_COLUMN = 2;
    private const int ATTEMPTS_COLUMN = 3;
    private const int MAX_ATTEMPTS = 5;
    private const int INITIAL_DELAY_SECONDS = 2;
    private const string ACTIONABLE = """
        n.destination=$p0 AND (
            (n.kind='call.unresolved' AND EXISTS (SELECT 1
            FROM unresolved WHERE correlation=n.reference))
            OR (n.kind IN ('review.pending','review.expiring') AND EXISTS (
                SELECT 1 FROM approvals WHERE id=n.reference AND expires>$p1
                AND revision=$p2 AND status='Waiting')))
        """;
    private readonly IDatabase _database;
    private readonly TimeProvider _clock;
    private readonly string? _destination;
}
