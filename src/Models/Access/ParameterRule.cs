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
}
