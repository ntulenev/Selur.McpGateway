using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Provides operator visibility into notification failures.
/// </summary>
public interface IDeliveryMonitor
{
    /// <summary>
    /// Counts events for the current destination without exposing its address.
    /// </summary>
    DeliveryStatus Status();
}
