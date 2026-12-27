namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Selects differences to stage.
/// </summary>
/// <param name="Revision">
/// The inspected live revision.
/// </param>
/// <param name="Keys">
/// The selected permission keys.
/// </param>
public sealed record CorrectionRequest(
    long Revision,
    string[] Keys);
