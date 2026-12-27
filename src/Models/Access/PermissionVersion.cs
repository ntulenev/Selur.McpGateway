namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies the assignment, grant or review control in a policy snapshot.
/// </summary>
public sealed record PermissionVersion
{
    /// <summary>
    /// Preserves the exact stored token for ordinal comparisons.
    /// </summary>
    /// <param name="value">
    /// The hexadecimal identifier assigned by the registry.
    /// </param>
    public PermissionVersion(string value)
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
