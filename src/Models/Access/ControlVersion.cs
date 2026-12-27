namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies the review and projection settings of a tool.
/// </summary>
public sealed record ControlVersion
{
    /// <summary>
    /// Preserves the exact stored token for ordinal comparisons.
    /// </summary>
    /// <param name="value">
    /// The hexadecimal identifier assigned by the registry.
    /// </param>
    public ControlVersion(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!Guid.TryParseExact(value, "N", out _) || value != value.Trim())
            throw new ArgumentException("Expected a compact policy identifier.",
                nameof(value));
        Value = value;
    }

    /// <summary>
    /// Gets the original hexadecimal token.
    /// </summary>
    public string Value { get; }
}
