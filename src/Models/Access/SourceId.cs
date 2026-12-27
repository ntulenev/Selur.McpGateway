using System.Text.RegularExpressions;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies a service without ambiguous tool delimiters.
/// </summary>
public sealed record SourceId
{
    /// <summary>
    /// Validates the identifier without changing its spelling.
    /// </summary>
    /// <param name="value">
    /// The exact identifier.
    /// </param>
    public SourceId(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!_format.IsMatch(value))
        {
            throw new ArgumentException("Invalid SourceId.", nameof(value));
        }

        Value = value;
    }

    /// <summary>
    /// Gets the validated identifier.
    /// </summary>
    public string Value { get; }

    private static readonly Regex _format = new(@"\A[a-z][a-z0-9-]{0,30}\z",
        RegexOptions.CultureInvariant);
}
