using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a policy edit.
/// </summary>
/// <param name="Assignment">
/// The target membership for an assignment edit.
/// </param>
/// <param name="Tool">
/// The registered tool for a grant or review edit.
/// </param>
/// <param name="Role">
/// The receiving role for a grant.
/// </param>
/// <param name="Rules">
/// The exact field restrictions.
/// </param>
/// <param name="Expires">
/// An optional grant deadline.
/// </param>
/// <param name="Enabled">
/// Whether to enable the permission or requirement.
/// </param>
/// <param name="Summary">
/// Summarizes the proposed change for administrator review.
/// </param>
/// <param name="Target">
/// Identifies the affected object without disclosing field values.
/// </param>
/// <param name="Key">
/// Distinguishes approval settings from grants to a role named review.
/// </param>
/// <param name="Origin">
/// The original qualified tool name for a mapped template.
/// </param>
/// <param name="Correction">
/// The local observations required for a corrective publication.
/// </param>
public sealed record PolicyEditResponse(
    AssignmentResponse? Assignment,
    ToolIdResponse? Tool,
    RoleIdResponse? Role,
    ParameterRuleResponse[] Rules,
    DateTimeOffset? Expires,
    bool Enabled,
    string Summary,
    string Target,
    string Key,
    string? Origin,
    CorrectionResponse? Correction)
{
    /// <summary>
    /// Maps the policy edit to the operator API.
    /// </summary>
    /// <param name="item">
    /// The policy edit to return.
    /// </param>
    public static PolicyEditResponse From(PolicyEdit item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Assignment == null ? null : AssignmentResponse.From(item.Assignment),
            item.Tool == null ? null : ToolIdResponse.From(item.Tool),
            item.Role == null ? null : RoleIdResponse.From(item.Role),
            [.. item.Rules.Select(ParameterRuleResponse.From)],
            item.Expires,
            item.Enabled,
            item.Summary,
            item.Target,
            item.Key,
            item.Origin,
            item.Correction == null ? null : CorrectionResponse.From(item.Correction));
    }
}
