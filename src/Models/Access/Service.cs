namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Registers an immutable destination for a source.
/// </summary>
/// <param name="Id">
/// The unique source prefix.
/// </param>
/// <param name="Endpoint">
/// The approved connection target.
/// </param>
public sealed record Service(
    SourceId Id,
    ServiceEndpoint Endpoint)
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
    /// Gets the observed policy revision for optimistic concurrency during discovery.
    /// </summary>
    public long? Revision { get; init; }

    /// <summary>
    /// Gets the explicitly imported REST operation, when present.
    /// </summary>
    public RestBinding? Binding { get; init; }

    /// <summary>
    /// Gets the durable identity of the explicitly imported mapping.
    /// </summary>
    public string? BindingId { get; init; }
}
