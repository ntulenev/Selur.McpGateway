namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Specifies a single role binding.
/// </summary>
/// <param name="Agent">
/// The target agent.
/// </param>
/// <param name="Role">
/// The access role.
/// </param>
/// <param name="Project">
/// The exact project.
/// </param>
public sealed record AssignmentRequest(
    string Agent,
    string Role,
    string Project)
{
    /// <summary>
    /// Gets the exclusive access deadline, or null for permanent access.
    /// </summary>
    public DateTimeOffset? Expires { get; init; }
}
