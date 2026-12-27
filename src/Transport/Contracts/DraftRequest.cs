namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Groups policy edits made against a known revision.
/// </summary>
/// <param name="Revision">
/// The base policy revision.
/// </param>
/// <param name="Edits">
/// The changes to compare.
/// </param>
public sealed record DraftRequest(
    long Revision,
    DraftEdit[] Edits);
