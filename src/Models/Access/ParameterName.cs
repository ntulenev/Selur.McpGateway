using System.Text.RegularExpressions;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies an allowed tool argument.
/// </summary>
public sealed record ParameterName
{
    /// <summary>
    /// Validates the identifier without changing its spelling.
    /// </summary>
    /// <param name="value">
    /// The exact identifier.
    /// </param>
    public ParameterName(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!_format.IsMatch(value))
        {
            throw new ArgumentException("Invalid ParameterName.", nameof(value));
        }

        Value = value;
    }

    /// <summary>
    /// Gets the validated identifier.
    /// </summary>
    public string Value { get; }

    private static readonly Regex _format = new(@"\A[a-zA-Z0-9_][a-zA-Z0-9._-]{0,63}\z",
        RegexOptions.CultureInvariant);
}
