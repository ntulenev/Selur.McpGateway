using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes the destination role and selected edits.
/// </summary>
/// <param name="Members">
/// All existing local memberships.
/// </param>
/// <param name="Comparison">
/// The tested comparison, absent when there are no edits.
/// </param>
public sealed record TemplatePreview(
    ImmutableArray<string> Members,
    PolicyPreview? Comparison);
