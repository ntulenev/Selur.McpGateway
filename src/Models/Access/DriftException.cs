namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Defers review for one observed version without extending access.
/// </summary>
/// <param name="Owner">
/// The accountable administrator.
/// </param>
/// <param name="Reason">
/// The selected reason code.
/// </param>
/// <param name="Until">
/// The exclusive UTC review deadline.
/// </param>
/// <param name="Observed">
/// The exact local permission accepted temporarily.
/// </param>
public sealed record DriftException(
    string Owner,
    string Reason,
    DateTimeOffset Until,
    PolicyPoint Observed)
{

    /// <summary>
    /// Validates a local exception against the live permission.
    /// </summary>
    /// <param name="owner">
    /// The administrator accepting this deviation.
    /// </param>
    /// <param name="reason">
    /// The selected reason code.
    /// </param>
    /// <param name="until">
    /// The review deadline in UTC.
    /// </param>
    /// <param name="now">
    /// The time of the comparison.
    /// </param>
    /// <param name="point">
    /// The observed permission.
    /// </param>
    public static DriftException Create(
        string owner,
        string reason,
        DateTimeOffset until,
        DateTimeOffset now,
        PolicyPoint point)
    {
        ArgumentNullException.ThrowIfNull(point);
        if (reason is not ("Migration" or "Incident" or "Local requirement"))
            throw new ArgumentException("Select an exception reason.");
        if (until.Offset != TimeSpan.Zero || until <= now ||
            until >= point.Edit.Expires || point.Registration == null)
            throw new ConflictException(
                "Review the exception before the grant expires." +
                " Use a future UTC deadline.");
        return new(owner, reason, until, point);
    }
}
