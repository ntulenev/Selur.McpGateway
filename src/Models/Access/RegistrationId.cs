namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies a particular registration of an agent or tool.
/// </summary>
public sealed record RegistrationId
{
    /// <summary>
    /// Preserves the exact stored token for ordinal comparisons.
    /// </summary>
    /// <param name="value">
    /// The hexadecimal identifier assigned by the registry.
    /// </param>
    public RegistrationId(string value)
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
