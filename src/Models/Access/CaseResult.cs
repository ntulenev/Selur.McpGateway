namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Compares one synthetic call at the same instant across two policies.
/// </summary>
/// <param name="Agent">
/// The synthetic agent name.
/// </param>
/// <param name="Tool">
/// The qualified tool.
/// </param>
/// <param name="Expected">
/// The expected decision.
/// </param>
/// <param name="Before">
/// The active policy outcome.
/// </param>
/// <param name="BeforeReason">
/// The active explanation.
/// </param>
/// <param name="After">
/// The proposed outcome.
/// </param>
/// <param name="AfterReason">
/// The proposed explanation.
/// </param>
public sealed record CaseResult(
    string Agent,
    string Tool,
    string Expected,
    string Before,
    string BeforeReason,
    string After,
    string AfterReason);
