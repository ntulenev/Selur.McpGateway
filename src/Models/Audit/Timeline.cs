namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Links a recorded call to any surviving review evidence.
/// </summary>
/// <param name="Correlation">
/// The attempt identifier.
/// </param>
/// <param name="Started">
/// The recorded UTC start.
/// </param>
/// <param name="Agent">
/// The authenticated caller.
/// </param>
/// <param name="Tool">
/// The qualified tool if recognized.
/// </param>
/// <param name="Outcome">
/// The original call result.
/// </param>
/// <param name="Reference">
/// The associated review.
/// </param>
/// <param name="Reviewer">
/// The operator who made the decision.
/// </param>
/// <param name="Decision">
/// The recorded review status.
/// </param>
/// <param name="Reason">
/// The controlled reason.
/// </param>
/// <param name="Decided">
/// The decision time in Unix milliseconds.
/// </param>
/// <param name="Dispatch">
/// The correlated dispatch attempt.
/// </param>
/// <param name="DispatchOutcome">
/// Its recorded outcome.
/// </param>
public sealed record Timeline(
    string Correlation,
    string Started,
    string Agent,
    string Tool,
    string Outcome,
    ApprovalId? Reference,
    string? Reviewer,
    string? Decision,
    ApprovalReason? Reason,
    long? Decided,
    string? Dispatch,
    string? DispatchOutcome)
{

    /// <summary>
    /// Gets the findings recorded for this attempt.
    /// </summary>
    public Finding[] Findings { get; init; } = [];

    /// <summary>
    /// Gets whether the outcome still requires investigation.
    /// </summary>
    public bool Unresolved { get; init; }

    /// <summary>
    /// Gets the exclusive destination lookup deadline in Unix milliseconds.
    /// </summary>
    public long? LookupUntil { get; init; }

    /// <summary>
    /// Gets the original policy evidence when it was recorded.
    /// </summary>
    public DecisionEvidence? Policy { get; init; }
}
