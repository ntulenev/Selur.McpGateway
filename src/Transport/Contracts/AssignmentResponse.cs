using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of an assignment.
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
/// <param name="Expires">
/// The exclusive access deadline, or null for permanent access.
/// </param>
/// <param name="Version">
/// The durable identifier of this saved permission version.
/// </param>
public sealed record AssignmentResponse(
    AgentIdResponse Agent,
    RoleIdResponse Role,
    ProjectIdResponse Project,
    DateTimeOffset? Expires,
    string? Version)
{
    /// <summary>
    /// Maps the assignment to the operator API.
    /// </summary>
    /// <param name="item">
    /// The assignment to return.
    /// </param>
    public static AssignmentResponse From(Assignment item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            AgentIdResponse.From(item.Agent),
            RoleIdResponse.From(item.Role),
            ProjectIdResponse.From(item.Project),
            item.Expires,
            item.Version?.Value);
    }
}
