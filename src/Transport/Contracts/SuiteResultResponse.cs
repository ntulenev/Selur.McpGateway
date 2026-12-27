using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a suite result.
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
/// <param name="Passed">
/// Whether the proposed policy meets all expectations.
/// </param>
public sealed record SuiteResultResponse(
    string Name,
    long Version,
    bool Required,
    CaseResultResponse[] Results,
    bool Passed)
{
    /// <summary>
    /// Maps the suite result to the operator API.
    /// </summary>
    /// <param name="item">
    /// The suite result to return.
    /// </param>
    public static SuiteResultResponse From(SuiteResult item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Name,
            item.Version,
            item.Required,
            [.. item.Results.Select(CaseResultResponse.From)],
            item.Passed);
    }
}
