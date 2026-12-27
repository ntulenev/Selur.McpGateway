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
    public AccessDecision Evaluate(
        AgentId agent,
        string tool,
        ImmutableArray<Argument> arguments)
    {
        if (Suspended.Contains(agent))
        {
            return new("Agent suspended");
        }
        var definition = Tools.SingleOrDefault(t => t.Id.Qualified == tool);
        if (definition == null)
        {
            return new("No applicable grant");
        }
        if (Services.Any(s => s.Id == definition.Id.Source && s.Disabled))
        {
            return new("Service suspended");
        }

        var candidates = (from member in Assignments
                          where member.Agent == agent
                          from grant in Grants
                          where grant.Tool.Id == definition.Id && grant.VisibleTo(member)
                          orderby grant.Role.Value, member.Project.Value
                          select (Assignment: member, Grant: grant)).ToArray();
        if (candidates.Length == 0)
        {
            return new("No applicable grant");
        }
        if (!candidates[0].Grant.Valid(arguments))
        {
            return new("Invalid input");
        }

        var active = candidates.Where(c => !(c.Assignment.Expires <= AsOf ||
            c.Grant.Expires <= AsOf)).ToArray();
        var project = false;
        var values = false;
        foreach (var pair in active)
        {
            var scoped = pair.Grant.MatchesProject(pair.Assignment, arguments);
            var permitted = pair.Grant.MatchesValues(arguments);
            if (scoped && permitted)
            {
                return new("Complete grant", pair);
            }
            project |= scoped;
            values |= permitted;
        }
        if (active.Length == 0 ||
            candidates.Any(c => c.Grant.Allows(c.Assignment, arguments)))
        {
            return new("Access expired");
        }
        if (!project)
        {
            return new("Project mismatch");
        }
        return new(values ? "No complete grant" : "Value outside grant");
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
