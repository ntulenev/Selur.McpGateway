namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Exposes credential identifiers and last authentication times without verifiers.
/// </summary>
/// <param name="Current">
/// The new or sole credential identifier.
/// </param>
/// <param name="CurrentUsed">
/// The last successful authentication in Unix milliseconds.
/// </param>
/// <param name="Previous">
/// The credential being retired, during overlap only.
/// </param>
/// <param name="PreviousUsed">
/// The retiring credential's last successful use.
/// </param>
/// <param name="Until">
/// The exclusive retirement deadline in Unix milliseconds.
/// </param>
public sealed record CredentialActivity(
    CredentialId Current,
    long? CurrentUsed,
    CredentialId? Previous,
    long? PreviousUsed,
    long? Until);
