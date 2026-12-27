namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Aggregate information about retained service calls.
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
public sealed record ServiceMetric(
    string Source,
    long Calls,
    long Failures,
    double AverageMs);
