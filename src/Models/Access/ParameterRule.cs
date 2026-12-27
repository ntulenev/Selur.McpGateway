using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Permits a field with optional restrictions on its string values.
/// </summary>
/// <param name="Name">
/// The permitted field.
/// </param>
/// <param name="Values">
/// Exact strings, or an empty list for any scalar.
/// </param>
public sealed record ParameterRule(
    ParameterName Name,
    ImmutableArray<string> Values)
{
    /// <summary>
    /// Checks a value without implicit conversions.
    /// </summary>
    /// <param name="argument">
    /// The supplied argument.
    /// </param>
    public bool Allows(Argument argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        return Name == argument.Name && (Values.IsEmpty ||
            argument.Kind == TypeCode.String && Values.Contains(argument.Value));
    }

    /// <summary>
    /// Checks whether every allowed argument in a second rule set remains permitted.
    /// </summary>
    /// <param name="candidate">
    /// The possibly wider rules.
    /// </param>
    /// <param name="expected">
    /// The rules to cover.
    /// </param>
    public static bool Covers(ImmutableArray<ParameterRule> candidate, ImmutableArray<ParameterRule> expected) =>
        expected.All(rule => candidate.Any(other => other.Name == rule.Name &&
            (other.Values.IsEmpty || (!rule.Values.IsEmpty && rule.Values.All(other.Values.Contains)))));
}
