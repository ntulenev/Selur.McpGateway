namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Selects saved access versions for a single draft comparison.
/// </summary>
/// <param name="Revision">
/// The report revision.
/// </param>
/// <param name="Days">
/// The rolling period to measure again.
/// </param>
/// <param name="Versions">
/// The selected version identifiers.
/// </param>
/// <param name="Until">
/// An earlier deadline or null for withdrawal.
/// </param>
public sealed record ReviewSelection(
    long Revision,
    int Days,
    string[] Versions,
    DateTimeOffset? Until);
