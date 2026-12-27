using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Reserves durable notifications for the single delivery worker.
/// </summary>
public interface INotificationQueue
{
    /// <summary>
    /// Charges one attempt before returning a due event, if available.
    /// </summary>
    OperatorNotification? Take();

    /// <summary>
    /// Removes an event after the receiver acknowledges it.
    /// </summary>
    /// <param name="eventId">
    /// The identifier of the accepted event.
    /// </param>
    void Complete(string eventId);
}
