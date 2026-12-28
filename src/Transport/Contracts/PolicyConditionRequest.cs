using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Carries a direct editor's revision and create or update intent.
/// </summary>
/// <param name="Revision">
/// The observed policy revision.
/// </param>
/// <param name="Create">
/// Whether to require a new permission.
/// </param>
public sealed record PolicyConditionRequest(long Revision, bool Create)
{
    /// <summary>
    /// Converts the observed state into a write precondition.
    /// </summary>
    public PolicyCondition ToCondition() => new(Revision, Create);
}
