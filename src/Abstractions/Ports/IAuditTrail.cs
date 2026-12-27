using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Provides append-only call history.
/// </summary>
public interface IAuditTrail
{
    /// <summary>
    /// Appends a decision to the audit trail.
    /// </summary>
    /// <param name="entry">
    /// The completed attempt.
    /// </param>
    void Append(CallRecord entry);

    /// <summary>
    /// Reads recent calls in reverse chronological order.
    /// </summary>
    ImmutableArray<CallRecord> History();
}
