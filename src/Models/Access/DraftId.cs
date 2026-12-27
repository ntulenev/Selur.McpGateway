namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies a temporary policy preview.
/// </summary>
/// <param name="Value">
/// The unique identifier.
/// </param>
public sealed record DraftId(
    Guid Value);
