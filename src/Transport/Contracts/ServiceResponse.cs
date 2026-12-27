namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Describes a registered service without its credentials.
/// </summary>
/// <param name="Source">
/// The catalog prefix.
/// </param>
/// <param name="Endpoint">
/// The registered URL.
/// </param>
public sealed record ServiceResponse(
    string Source,
    string Endpoint)
{
    /// <summary>
    /// Gets whether the service is excluded from agent calls.
    /// </summary>
    public bool Disabled { get; init; }

    /// <summary>
    /// Gets the time of the last successful catalog update.
    /// </summary>
    public DateTimeOffset? Discovered { get; init; }

    /// <summary>
    /// Gets the fixed response selection for an imported operation.
    /// </summary>
    public string[]? ImportedFields { get; init; }
}
