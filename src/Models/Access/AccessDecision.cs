namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes one policy result without retaining proposed argument values.
/// </summary>
/// <param name="Reason">
/// A controlled explanation for operators.
/// </param>
/// <param name="Binding">
/// The single complete authorization, if any.
/// </param>
public sealed record AccessDecision(
    string Reason,
    (Assignment Assignment, Grant Grant)? Binding = null)
{
    /// <summary>
    /// Gets the expected policy result before reservation and runtime limits.
    /// </summary>
    public string Result => Binding is not { } pair ? "Deny" :
        pair.Grant.Tool.Review ? "Require review" : "Allow";
}
