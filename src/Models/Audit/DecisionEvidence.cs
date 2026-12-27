using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Retains the policy decision independently of later administrative changes.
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
public sealed record DecisionEvidence(
    long Revision,
    string Reason,
    string? Role,
    PermissionVersion? AssignmentVersion,
    PermissionVersion? GrantVersion,
    string? Reservation = null);
