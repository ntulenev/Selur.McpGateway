using System.Text.RegularExpressions;

namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// A case identifier linking a finding to its supporting evidence.
/// </summary>
public sealed record EvidenceReference
{
    /// <summary>
    /// Accepts an uppercase case prefix and a numeric identifier.
    /// </summary>
    /// <param name="value">
    /// The exact case identifier without notes or payloads.
    /// </param>
    public EvidenceReference(string value)
    {
        if (value == null || !_format.IsMatch(value))
            throw new ArgumentException("Supply a case ID.", nameof(value));
        Value = value;
    }

    /// <summary>
    /// Gets the original case identifier.
    /// </summary>
    public string Value { get; }

    private static readonly Regex _format = new(@"\A[A-Z]{1,12}-[0-9]{1,12}\z",
        RegexOptions.CultureInvariant);
}
