namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Selects retained policy revisions by an exclusive cursor and exact filters.
/// </summary>
/// <param name="Before">
/// The previous page boundary.
/// </param>
/// <param name="Revision">
/// A single revision.
/// </param>
/// <param name="Actor">
/// The acting operator.
/// </param>
/// <param name="Agent">
/// The assigned agent.
/// </param>
/// <param name="Role">
/// The affected role.
/// </param>
/// <param name="Tool">
/// The qualified tool.
/// </param>
/// <param name="Version">
/// The permission version introduced by this change.
/// </param>
public sealed record HistoryQuery(
    long? Before = null,
    long? Revision = null,
    string? Actor = null,
    string? Agent = null,
    string? Role = null,
    string? Tool = null,
    string? Version = null);
