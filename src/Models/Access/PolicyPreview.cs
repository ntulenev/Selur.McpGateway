namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes the effective access differences of a specific draft.
/// </summary>
/// <param name="Id">
/// The opaque draft reference.
/// </param>
/// <param name="Changes">
/// The staged policy targets.
/// </param>
/// <param name="Impact">
/// The affected agents, projects and tools.
/// </param>
/// <param name="Approvals">
/// The live approvals invalidated on publication.
/// </param>
/// <param name="Until">
/// The exclusive review deadline.
/// </param>
public sealed record PolicyPreview(
    Guid Id,
    string[] Changes,
    string[] Impact,
    string[] Approvals,
    DateTimeOffset Until);
