namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Compares the access granted by one role within a project.
/// </summary>
/// <param name="Assignment">
/// The membership providing the role.
/// </param>
/// <param name="Grant">
/// The corresponding tool permission.
/// </param>
internal sealed record EffectiveBinding(Assignment Assignment, Grant Grant)
{
    /// <summary>
    /// Gets the access report label shared by overlapping roles.
    /// </summary>
    internal string Scope =>
        $"{Assignment.Agent.Value} / {Assignment.Project.Value}" +
        $" / {Grant.Tool.Id.Qualified}";

    /// <summary>
    /// Compares decisions within the same scope regardless of rule ordering.
    /// </summary>
    /// <param name="other">
    /// The binding at the corresponding role position.
    /// </param>
    internal bool Matches(EffectiveBinding other) =>
        Assignment.Role == other.Assignment.Role &&
        Assignment.Expires == other.Assignment.Expires &&
        Grant.Expires == other.Grant.Expires &&
        Grant.Tool.Review == other.Grant.Tool.Review &&
        ParameterRule.Equivalent(Grant.Rules, other.Grant.Rules);
}
