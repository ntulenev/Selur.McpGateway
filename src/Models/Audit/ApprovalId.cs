namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Identifies one review of a tool call.
/// </summary>
/// <param name="Value">
/// The identifier assigned when the request enters review.
/// </param>
public sealed record ApprovalId(
    Guid Value);
