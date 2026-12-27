namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Reports outstanding notifications for the configured destination.
/// </summary>
/// <param name="Enabled">
/// Whether a receiver is configured.
/// </param>
/// <param name="Scheduled">
/// Actionable events awaiting the first attempt.
/// </param>
/// <param name="Retrying">
/// Unconfirmed events with attempts remaining.
/// </param>
/// <param name="Exhausted">
/// Actionable events that reached the retry limit.
/// </param>
public sealed record DeliveryStatus(
    bool Enabled,
    int Scheduled,
    int Retrying,
    int Exhausted);
