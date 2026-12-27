using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Summarizes pending approvals and unresolved calls.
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
public sealed record OperatorAlertsResponse(
    int Pending,
    int Expiring,
    int Unresolved)
{
    /// <summary>
    /// Maps the operator alerts to the operator API.
    /// </summary>
    /// <param name="item">
    /// The operator alerts to return.
    /// </param>
    public static OperatorAlertsResponse From(OperatorAlerts item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Pending,
            item.Expiring,
            item.Unresolved);
    }
}
