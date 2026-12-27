namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Counts actionable reviews and uncertain dispatches.
/// </summary>
/// <param name="Pending">
/// The total awaiting a decision.
/// </param>
/// <param name="Expiring">
/// The pending subset expiring within two minutes.
/// </param>
/// <param name="Unresolved">
/// All dispatches that still need investigation.
/// </param>
public sealed record OperatorAlerts(
    int Pending,
    int Expiring,
    int Unresolved)
{
    /// <summary>
    /// Gets the reminder interval before expiry.
    /// </summary>
    public static TimeSpan Reminder { get; } = TimeSpan.FromMinutes(REMINDER_MINUTES);

    private const int REMINDER_MINUTES = 2;
}
