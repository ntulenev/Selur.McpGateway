using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies a saved revision of operator-supplied policy examples.
/// </summary>
/// <param name="Name">
/// The stable suite identifier.
/// </param>
/// <param name="Version">
/// The saved revision, zero for a new proposal.
/// </param>
/// <param name="Required">
/// Whether failed checks prevent draft publication.
/// </param>
/// <param name="Cases">
/// The ordered test cases.
/// </param>
public sealed record PolicySuite(
    string Name,
    long Version,
    bool Required,
    ImmutableArray<PolicyCase> Cases)
{
    /// <summary>
    /// Validates the size and result vocabulary before a revision is saved.
    /// </summary>
    public void Validate()
    {
        if (Name == null || !System.Text.RegularExpressions.Regex.IsMatch(Name,
            @"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,39}\z") ||
            Version < 0 || Cases.IsDefault || Cases.Length > MAX_CASES ||
                (Required && Cases.IsEmpty) ||
            Cases.Any(c => c == null || c.Arguments.IsDefault ||
                c.Arguments.Length > MAX_FIELDS ||
                c.Arguments.Select(a => a.Name).Distinct()
                    .Count() != c.Arguments.Length ||
                c.Expected is not ("Deny" or "Allow" or "Require review")))
        {
            throw new ArgumentException("Supply a valid policy test suite.");
        }
    }

    /// <summary>
    /// Evaluates the same cases without reserving or dispatching operations.
    /// </summary>
    /// <param name="before">
    /// The active policy.
    /// </param>
    /// <param name="after">
    /// The policy with all proposed changes.
    /// </param>
    public SuiteResult Check(DirectorySnapshot before, DirectorySnapshot after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var results = Cases.Select(c =>
        {
            var name = c.Tool.Qualified;
            var live = before.Evaluate(c.Agent, name, c.Arguments);
            var proposed = after.Evaluate(c.Agent, name, c.Arguments);
            return new CaseResult(c.Agent.Value,
                name, c.Expected, live.Result, live.Reason,
                proposed.Result, proposed.Reason);
        });
        return new(Name, Version, Required, [.. results]);
    }

    private const int MAX_CASES = 32;
    private const int MAX_FIELDS = 32;
}
