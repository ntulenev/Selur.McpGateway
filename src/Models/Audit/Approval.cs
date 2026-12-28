namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// A redacted operation awaiting review or already decided.
/// </summary>
/// <param name="Id">
/// The opaque review reference.
/// </param>
/// <param name="Agent">
/// The requesting agent.
/// </param>
/// <param name="Tool">
/// The qualified tool.
/// </param>
/// <param name="Project">
/// The validated project.
/// </param>
/// <param name="Fields">
/// Names of arguments without their values.
/// </param>
/// <param name="Expires">
/// The exclusive retry deadline.
/// </param>
/// <param name="Status">
/// The current state.
/// </param>
/// <param name="Reviewer">
/// The deciding operator.
/// </param>
/// <param name="Reason">
/// The selected decision reason.
/// </param>
public sealed record Approval(
    ApprovalId Id,
    string Agent,
    string Tool,
    string Project,
    string Fields,
    DateTimeOffset Expires,
    string Status,
    string? Reviewer,
    ApprovalReason? Reason);
