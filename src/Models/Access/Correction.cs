namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Binds a staged correction to one pinned and observed version.
/// </summary>
/// <param name="Name">
/// The baseline name.
/// </param>
/// <param name="Version">
/// The baseline version.
/// </param>
/// <param name="Observed">
/// The grant version accepted for comparison.
/// </param>
public sealed record Correction(
    string Name,
    long Version,
    PolicyPoint Observed);
