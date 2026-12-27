namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Usage of a single agent or downstream service.
/// </summary>
/// <param name="Name">
/// The affected account or service.
/// </param>
/// <param name="Limit">
/// Zero for unlimited, otherwise a ceiling.
/// </param>
/// <param name="Used">
/// Current usage.
/// </param>
public sealed record Usage(
    string Name,
    int Limit,
    int Used);
