using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Records the exact suite revision evaluated for a draft.
/// </summary>
/// <param name="Name">
/// The suite identifier.
/// </param>
/// <param name="Version">
/// The version compared.
/// </param>
/// <param name="Required">
/// Whether a mismatch blocks publishing.
/// </param>
/// <param name="Results">
/// The ordered comparisons.
/// </param>
public sealed record SuiteResult(
    string Name,
    long Version,
    bool Required,
    ImmutableArray<CaseResult> Results)
{
    /// <summary>
    /// Gets whether the proposed policy meets all expectations.
    /// </summary>
    public bool Passed => Results.All(c => c.After == c.Expected);
}
