namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Binds a role to one agent in a single project.
/// </summary>
/// <param name="Agent">
/// The account receiving access.
/// </param>
/// <param name="Role">
/// The set of grants.
/// </param>
/// <param name="Project">
/// The only project covered by this assignment.
/// </param>
public sealed record Assignment(
    AgentId Agent,
    RoleId Role,
    ProjectId Project)
{
    /// <summary>
    /// Gets the exclusive access deadline, or null for permanent access.
    /// </summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>
    /// Gets the durable identifier of this saved permission version.
    /// </summary>
    public PermissionVersion? Version { get; init; }
}
