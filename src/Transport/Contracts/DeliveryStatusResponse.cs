using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a delivery status.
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
public sealed record DeliveryStatusResponse(
    bool Enabled,
    int Scheduled,
    int Retrying,
    int Exhausted)
{
    /// <summary>
    /// Maps the delivery status to the operator API.
    /// </summary>
    /// <param name="item">
    /// The delivery status to return.
    /// </param>
    public static DeliveryStatusResponse From(DeliveryStatus item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Enabled,
            item.Scheduled,
            item.Retrying,
            item.Exhausted);
    }
}
