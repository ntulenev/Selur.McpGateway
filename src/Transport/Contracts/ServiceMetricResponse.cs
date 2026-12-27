using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a service metric.
/// </summary>
/// <param name="Source">
/// The service prefix.
/// </param>
/// <param name="Calls">
/// Number of completed dispatches.
/// </param>
/// <param name="Failures">
/// Failed or uncertain dispatches.
/// </param>
/// <param name="AverageMs">
/// Mean duration in milliseconds.
/// </param>
public sealed record ServiceMetricResponse(
    string Source,
    long Calls,
    long Failures,
    double AverageMs)
{
    /// <summary>
    /// Maps the service metric to the operator API.
    /// </summary>
    /// <param name="item">
    /// The service metric to return.
    /// </param>
    public static ServiceMetricResponse From(ServiceMetric item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Source,
            item.Calls,
            item.Failures,
            item.AverageMs);
    }
}
