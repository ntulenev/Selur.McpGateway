using System.Collections.Immutable;

using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Coordinates operator reviews and outstanding requests.
/// </summary>
public interface IApprovalAdministration
{
    /// <summary>
    /// Lists the most recent review requests.
    /// </summary>
    ImmutableArray<Approval> Approvals();

    /// <summary>
    /// Decides an active review request.
    /// </summary>
    /// <param name="id">
    /// The review reference.
    /// </param>
    /// <param name="approve">
    /// Whether to approve.
    /// </param>
    /// <param name="reason">
    /// The reason code.
    /// </param>
    void Decide(ApprovalId id, bool approve, ApprovalReason reason);

    /// <summary>
    /// Counts actionable items beyond the first history page.
    /// </summary>
    OperatorAlerts Alerts();

    /// <summary>
    /// Lists currently actionable review requests.
    /// </summary>
    /// <param name="expiring">
    /// Whether to include only items due within two minutes.
    /// </param>
    ImmutableArray<Approval> Waiting(bool expiring);
}
