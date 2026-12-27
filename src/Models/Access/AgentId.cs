using System.Text.RegularExpressions;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies an agent account.
/// </summary>
public sealed record AgentId
{
    /// <summary>
    /// Validates the identifier without changing its spelling.
    /// </summary>
    /// <param name="value">
    /// The exact identifier.
    /// </param>
    public AgentId(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!_format.IsMatch(value))
        {
            throw new ArgumentException("Invalid AgentId.", nameof(value));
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
