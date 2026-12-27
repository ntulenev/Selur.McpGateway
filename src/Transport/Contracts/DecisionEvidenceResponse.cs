using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Identifies the policy records used for a call decision.
/// </summary>
/// <param name="Revision">
/// The evaluated policy revision.
/// </param>
/// <param name="Reason">
/// The controlled access explanation.
/// </param>
/// <param name="Role">
/// The matching role, if any.
/// </param>
/// <param name="AssignmentVersion">
/// The exact membership version.
/// </param>
/// <param name="GrantVersion">
/// The exact grant version.
/// </param>
/// <param name="Reservation">
/// A later refusal before dispatch, if any.
/// </param>
public sealed record DecisionEvidenceResponse(
    long Revision,
    string Reason,
    string? Role,
    string? AssignmentVersion,
    string? GrantVersion,
    string? Reservation)
{
    /// <summary>
    /// Maps the decision evidence to the operator API.
    /// </summary>
    /// <param name="item">
    /// The decision evidence to return.
    /// </param>
    public static DecisionEvidenceResponse From(DecisionEvidence item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Revision,
            item.Reason,
            item.Role,
            item.AssignmentVersion?.Value,
            item.GrantVersion?.Value,
            item.Reservation);
    }
}
