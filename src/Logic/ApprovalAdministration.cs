using System.Collections.Immutable;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Coordinates operator reviews and outstanding requests.
/// </summary>
public sealed class ApprovalAdministration : IApprovalAdministration
{
    /// <summary>
    /// Sets up approval decisions and queue monitoring.
    /// </summary>
    /// <param name="registry">
    /// Reads pending requests and alerts and commits operator decisions.
    /// </param>
    public ApprovalAdministration(
        IApprovalStore registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    /// <inheritdoc/>
    public ImmutableArray<Approval> Approvals() => _registry.Approvals();

    /// <inheritdoc/>
    public void Decide(
        ApprovalId id,
        bool approve,
        ApprovalReason reason) => _registry.Decide(id, approve, reason);

    /// <inheritdoc/>
    public OperatorAlerts Alerts() => _registry.Alerts();

    /// <inheritdoc/>
    public ImmutableArray<Approval> Waiting(bool expiring) => _registry.Waiting(expiring);

    private readonly IApprovalStore _registry;
}
