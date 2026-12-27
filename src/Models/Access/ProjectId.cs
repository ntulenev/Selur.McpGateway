using System.Text.RegularExpressions;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies a project, matched exactly.
/// </summary>
public sealed record ProjectId
{
    /// <summary>
    /// Validates the identifier without changing its spelling.
    /// </summary>
    /// <param name="value">
    /// The exact identifier.
    /// </param>
    public ProjectId(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!_format.IsMatch(value))
        {
            throw new ArgumentException("Invalid ProjectId.", nameof(value));
        }

        Value = value;
    }

    /// <summary>
    /// Gets the validated identifier.
    /// </summary>
    public string Value { get; }

    private static readonly Regex _format = new(@"\A[a-zA-Z0-9][a-zA-Z0-9._-]{0,62}\z",
        RegexOptions.CultureInvariant);
}
