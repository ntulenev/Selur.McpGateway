using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a timeline.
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
/// <param name="Findings">
/// The findings recorded for this attempt.
/// </param>
/// <param name="Unresolved">
/// Whether the outcome still requires investigation.
/// </param>
/// <param name="LookupUntil">
/// The exclusive destination lookup deadline in Unix milliseconds.
/// </param>
/// <param name="Policy">
/// The original policy evidence when it was recorded.
/// </param>
public sealed record TimelineResponse(
    string Correlation,
    string Started,
    string Agent,
    string Tool,
    string Outcome,
    string? Reference,
    string? Reviewer,
    string? Decision,
    string? Reason,
    long? Decided,
    string? Dispatch,
    string? DispatchOutcome,
    FindingResponse[] Findings,
    bool Unresolved,
    long? LookupUntil,
    DecisionEvidenceResponse? Policy)
{
    /// <summary>
    /// Maps the timeline to the operator API.
    /// </summary>
    /// <param name="item">
    /// The timeline to return.
    /// </param>
    public static TimelineResponse From(Timeline item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Correlation,
            item.Started,
            item.Agent,
            item.Tool,
            item.Outcome,
            item.Reference?.Value.ToString("N"),
            item.Reviewer,
            item.Decision,
            item.Reason?.Value,
            item.Decided,
            item.Dispatch,
            item.DispatchOutcome,
            [.. item.Findings.Select(FindingResponse.From)],
            item.Unresolved,
            item.LookupUntil,
            item.Policy == null ? null : DecisionEvidenceResponse.From(item.Policy));
    }
}
