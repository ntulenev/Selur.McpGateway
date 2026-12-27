namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// A permitted operation bound to a specific policy snapshot.
/// </summary>
/// <param name="Revision">
/// The checked policy revision.
/// </param>
/// <param name="Deadline">
/// The earliest relevant permission expiry.
/// </param>
/// <param name="Project">
/// The scope covered by the assignment.
/// </param>
/// <param name="Fingerprint">
/// A digest for exact retry matching, null for unreviewed calls.
/// </param>
/// <param name="Fields">
/// The redacted argument names.
/// </param>
public sealed record DispatchIntent(
    long Revision,
    DateTimeOffset? Deadline,
    string Project,
    string? Fingerprint,
    string Fields)
{

    /// <summary>
    /// Gets the verified outcome window for a REST mutation.
    /// </summary>
    public int RetentionHours { get; init; }
}
