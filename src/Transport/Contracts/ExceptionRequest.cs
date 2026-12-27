namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Requests a temporary exception for a single observed permission.
/// </summary>
/// <param name="Revision">
/// The inspected live policy revision.
/// </param>
/// <param name="Key">
/// The selected permission.
/// </param>
/// <param name="Reason">
/// The exception reason.
/// </param>
/// <param name="Until">
/// The UTC deadline.
/// </param>
public sealed record ExceptionRequest(
    long Revision,
    string Key,
    string Reason,
    DateTimeOffset Until);
