namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Presents only administrative metadata.
/// </summary>
/// <param name="Agents">
/// The active account names.
/// </param>
/// <param name="Services">
/// The service directory.
/// </param>
/// <param name="Tools">
/// The discovered catalog.
/// </param>
/// <param name="Assignments">
/// The role bindings.
/// </param>
/// <param name="Grants">
/// The active policies.
/// </param>
public sealed record DirectoryResponse(
    string[] Agents,
    ServiceResponse[] Services,
    ToolResponse[] Tools,
    AssignmentRequest[] Assignments,
    PolicyContract[] Grants)
{
    /// <summary>
    /// Lists unavailable accounts.
    /// </summary>
    public string[] Suspended { get; init; } = [];

    /// <summary>
    /// Gets current calls per agent in the last minute.
    /// </summary>
    public UsageResponse[] Budgets { get; init; } = [];

    /// <summary>
    /// Gets in-flight dispatches per service.
    /// </summary>
    public UsageResponse[] Capacity { get; init; } = [];

    /// <summary>
    /// Gets the version used to detect stale changes.
    /// </summary>
    public long Revision { get; init; }

    /// <summary>
    /// Gets the server time used to evaluate access in this snapshot.
    /// </summary>
    public DateTimeOffset AsOf { get; init; }
}
