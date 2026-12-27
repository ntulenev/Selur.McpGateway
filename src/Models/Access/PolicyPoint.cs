namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies the saved state of one permission, including an absent target.
/// </summary>
/// <param name="Edit">
/// An edit that would produce this value.
/// </param>
/// <param name="Registration">
/// The agent or catalog entry identity.
/// </param>
/// <param name="Version">
/// The matched assignment, grant or review control version.
/// </param>
/// <param name="Generation">
/// The last explicit edit, including removal.
/// </param>
/// <param name="Controls">
/// The version of the tool controls affecting this permission.
/// </param>
public sealed record PolicyPoint(
    PolicyEdit Edit,
    string? Registration,
    string? Version,
    long Generation,
    string? Controls);
