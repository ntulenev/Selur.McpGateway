namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Pins one local grant with its catalog identity and required controls.
/// </summary>
/// <param name="Point">
/// The exact published permission and source mapping.
/// </param>
/// <param name="Contract">
/// The tool contract at the pinned revision.
/// </param>
public sealed record BaselineEntry(
    PolicyPoint Point,
    TemplateGrant Contract);
