namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies a retained baseline version.
/// </summary>
/// <param name="Name">
/// The baseline name.
/// </param>
/// <param name="Version">
/// The pinned version.
/// </param>
/// <param name="Role">
/// The local role name.
/// </param>
/// <param name="Author">
/// The administrator who pinned this version.
/// </param>
/// <param name="Revision">
/// The source policy revision.
/// </param>
public sealed record BaselineVersion(
    string Name,
    long Version,
    string Role,
    string Author,
    long Revision);
