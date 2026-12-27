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
        where assignment.Expires is null || AsOf < assignment.Expires
        from grant in Grants
        where grant.Expires is null || AsOf < grant.Expires
        where !Services.Any(s => s.Id == grant.Tool.Id.Source && s.Disabled)
        where grant.Tool.Supported && grant.VisibleTo(assignment)
        select (assignment, grant);

    /// <summary>
    /// Identifies suspended accounts that retain their assignments.
    /// </summary>
    public ImmutableArray<AgentId> Suspended { get; init; } = [];

    /// <summary>
    /// Gets the instant used to evaluate access.
    /// </summary>
    public DateTimeOffset AsOf { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Finds a complete grant for a proposed call.
    /// </summary>
    /// <param name="agent">
    /// The acting account.
    /// </param>
    /// <param name="tool">
    /// The qualified tool.
    /// </param>
    /// <param name="arguments">
    /// The typed arguments.
    /// </param>
    public (Assignment Assignment, Grant Grant)? Match(AgentId agent, string tool, ImmutableArray<Argument> arguments)
    {
        foreach (var binding in Effective(agent))
        {
            if (binding.Grant.Tool.Id.Qualified == tool && binding.Grant.Allows(binding.Assignment, arguments))
            {
                return binding;
            }
        }
        return null;
    }

    /// <summary>
    /// Gets the sequence of the latest policy edit.
    /// </summary>
    public long Revision { get; init; }

    /// <summary>
    /// Gets current calls per agent in the last minute.
    /// </summary>
    public ImmutableArray<Usage> Budgets { get; init; } = [];

    /// <summary>
    /// Gets in-flight dispatches per service.
    /// </summary>
    public ImmutableArray<Usage> Capacity { get; init; } = [];
}
