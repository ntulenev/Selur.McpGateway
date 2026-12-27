using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Provides a consistent view of registered accounts and permissions.
/// </summary>
/// <param name="Agents">
/// The active accounts.
/// </param>
/// <param name="Services">
/// The configured servers.
/// </param>
/// <param name="Tools">
/// The discovered tools.
/// </param>
/// <param name="Assignments">
/// The active role bindings.
/// </param>
/// <param name="Grants">
/// The approved tool policies.
/// </param>
public sealed record DirectorySnapshot(
    ImmutableArray<AgentId> Agents,
    ImmutableArray<Service> Services,
    ImmutableArray<ToolDefinition> Tools,
    ImmutableArray<Assignment> Assignments,
    ImmutableArray<Grant> Grants)
{
    /// <summary>
    /// Gets the effective grants for the named agent across projects.
    /// </summary>
    /// <param name="agent">
    /// The authenticated agent.
    /// </param>
    public IEnumerable<(Assignment Assignment, Grant Grant)> Effective(AgentId agent) =>
        from assignment in Assignments
        where assignment.Agent == agent && !Suspended.Contains(agent)
        from grant in Grants
        where grant.VisibleTo(assignment)
        select (assignment, grant);

    /// <summary>
    /// Identifies suspended accounts that retain their assignments.
    /// </summary>
    public ImmutableArray<AgentId> Suspended { get; init; } = [];
}
