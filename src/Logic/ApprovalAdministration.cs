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
    /// Connects the dependencies for this operation.
    /// </summary>
    /// <param name="registry">
    /// The transaction coordinator or store for this use case.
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
        Guid id,
        bool approve,
        string reason) => _registry.Decide(id, approve, reason);

    /// <inheritdoc/>
    public OperatorAlerts Alerts() => _registry.Alerts();

    /// <inheritdoc/>
    public ImmutableArray<Approval> Waiting(bool expiring) => _registry.Waiting(expiring);

    private readonly IApprovalStore _registry;
}
