using ModelContextProtocol.Protocol;

namespace Selur.McpGateway.ReleaseAgent;

/// <summary>
/// Builds a release report using a constrained set of discovered reads.
/// </summary>
internal interface IReleaseModel
{
    /// <summary>
    /// Asks for both project facts and summarizes them.
    /// </summary>
    /// <param name="tools">
    /// Tools exposed through the agent's gateway catalog.
    /// </param>
    /// <param name="read">
    /// Executes one validated project read.
    /// </param>
    /// <param name="cancellationToken">
    /// The deadline for the report.
    /// </param>
    Task<string> ReportAsync(
        IReadOnlyCollection<Tool> tools,
        Func<string, Task<string>> read,
        CancellationToken cancellationToken);
}
