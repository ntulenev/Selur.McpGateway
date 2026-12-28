namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies one agent credential during rotation and handover.
/// </summary>
/// <param name="Value">
/// The public identifier of the credential, independent of its token.
/// </param>
public sealed record CredentialId(
    Guid Value);
