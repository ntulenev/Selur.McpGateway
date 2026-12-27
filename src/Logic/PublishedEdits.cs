using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Keeps only the data required to stage an immediate reversal.
/// </summary>
/// <param name="Id">
/// The comparison that was published.
/// </param>
/// <param name="Revision">
/// The resulting revision.
/// </param>
/// <param name="Inverse">
/// The edits to restore.
/// </param>
internal sealed record PublishedEdits(DraftId Id,
    long Revision, ImmutableArray<PolicyEdit> Inverse);
