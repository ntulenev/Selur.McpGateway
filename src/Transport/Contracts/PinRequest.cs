namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Confirms the policy and baseline versions to pin.
/// </summary>
/// <param name="Name">
/// The baseline name.
/// </param>
/// <param name="Role">
/// The local role.
/// </param>
/// <param name="Revision">
/// The reviewed live policy revision.
/// </param>
/// <param name="Replace">
/// The baseline version to replace, or zero to create.
/// </param>
public sealed record PinRequest(
    string Name,
    string Role,
    long Revision,
    long Replace);
