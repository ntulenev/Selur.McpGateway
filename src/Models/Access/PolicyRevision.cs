using System.Collections.Immutable;

using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Pairs a retained change summary with available administrator evidence.
/// </summary>
/// <param name="Revision">
/// The committed revision.
/// </param>
/// <param name="Summary">
/// The actor, timestamp, action and retained review.
/// </param>
/// <param name="Changes">
/// Versioned edits or an empty list for summary-only entries.
/// </param>
public sealed record PolicyRevision(
    long Revision,
    Change Summary,
    ImmutableArray<PolicyDelta> Changes);
