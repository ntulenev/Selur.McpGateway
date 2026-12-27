using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Reads attributed access reports and operator changes.
/// </summary>
public interface IAccessReportReader
{
    /// <summary>
    /// Returns the latest policy changes.
    /// </summary>
    ImmutableArray<Change> Changes();

    /// <summary>
    /// Lists standing access and its attributed dispatch history.
    /// </summary>
    /// <param name="days">
    /// The rolling period in days, from one to 365.
    /// </param>
    AccessReport AccessReview(int days);
}
