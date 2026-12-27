using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Permits a field with optional restrictions on its string values.
/// </summary>
public sealed record ParameterRule
{
    /// <summary>
    /// Validates a new restriction without changing case or whitespace.
    /// </summary>
    /// <param name="name">
    /// The permitted field.
    /// </param>
    /// <param name="values">
    /// Exact strings, or an empty array for any scalar.
    /// </param>
    public ParameterRule(ParameterName name, ImmutableArray<string> values)
        : this(name, values, fromStorage: false)
    {
    }

    private ParameterRule(
        ParameterName name,
        ImmutableArray<string> values,
        bool fromStorage)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (values.IsDefault || values.Any(value =>
            value == null || (!fromStorage && value.Length == 0)))
            throw new ArgumentException("Supply nonempty strings.", nameof(values));

        Name = name;
        Values = [.. values.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Reads legacy rules without discarding an exact empty string.
    /// </summary>
    /// <param name="name">
    /// The stored field.
    /// </param>
    /// <param name="values">
    /// The stored list, which can contain legacy duplicates.
    /// </param>
    internal static ParameterRule Restore(
        ParameterName name,
        ImmutableArray<string> values) => new(name, values, fromStorage: true);

    /// <summary>
    /// Gets the permitted field.
    /// </summary>
    public ParameterName Name { get; }

    /// <summary>
    /// Gets the distinct values, or an empty array for unrestricted access.
    /// </summary>
    public ImmutableArray<string> Values { get; }

    /// <summary>
    /// Checks whether two sets of restrictions permit the same inputs.
    /// </summary>
    /// <param name="left">
    /// The first set of field rules.
    /// </param>
    /// <param name="right">
    /// The second set of field rules.
    /// </param>
    public static bool Equivalent(
        ImmutableArray<ParameterRule> left,
        ImmutableArray<ParameterRule> right) =>
        Covers(left, right) && Covers(right, left);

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
    public static bool Covers(
        ImmutableArray<ParameterRule> candidate,
        ImmutableArray<ParameterRule> expected) =>
        expected.All(rule => candidate.Any(other => other.Name == rule.Name &&
            (other.Values.IsEmpty || (!rule.Values.IsEmpty &&
                rule.Values.All(other.Values.Contains)))));
}
