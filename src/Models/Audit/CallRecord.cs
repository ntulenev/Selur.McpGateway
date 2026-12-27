using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Captures the decision and outcome without storing any call arguments.
/// </summary>
/// <param name="Timestamp">
/// The UTC start of the attempt.
/// </param>
/// <param name="Agent">
/// The authenticated caller.
/// </param>
/// <param name="Tool">
/// The requested catalog tool, if recognized.
/// </param>
/// <param name="Allowed">
/// Whether the policy allowed dispatch.
/// </param>
/// <param name="Outcome">
/// A controlled outcome label.
/// </param>
/// <param name="Duration">
/// The elapsed time through policy and dispatch.
/// </param>
public sealed record CallRecord(
    DateTimeOffset Timestamp,
    AgentId Agent,
    ToolId? Tool,
    bool Allowed,
    string Outcome,
    TimeSpan Duration)
{
    /// <summary>
    /// Identifies a call across dispatch and recovery.
    /// </summary>
    public string Correlation { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Gets the stable pagination cursor.
    /// </summary>
    public long Sequence { get; init; }

    /// <summary>
    /// Gets the original policy evidence when it was recorded.
    /// </summary>
    public DecisionEvidence? Policy { get; init; }
}
