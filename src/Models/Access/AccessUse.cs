namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Records only calls authorized by one exact policy version.
/// </summary>
/// <param name="Count">
/// Number of permitted dispatches in the window.
/// </param>
/// <param name="LastUsed">
/// The most recent reservation, including failed downstream calls.
/// </param>
public sealed record AccessUse(
    long Count,
    DateTimeOffset? LastUsed);
