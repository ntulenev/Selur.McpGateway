using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Discovers, compares and updates downstream service catalogs.
/// </summary>
public interface ICatalogAdministration
{
    /// <summary>
    /// Discovers and registers a service.
    /// </summary>
    /// <param name="service">
    /// The new source.
    /// </param>
    /// <param name="key">
    /// The service credential.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    Task ConnectAsync(
        Service service,
        ServiceKey key,
        CancellationToken cancellationToken);

    /// <summary>
    /// Refreshes discovery, optionally replacing the key.
    /// </summary>
    /// <param name="source">
    /// The existing source.
    /// </param>
    /// <param name="replacement">
    /// A new key or null to reuse the current key.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals cancellation.
    /// </param>
    /// <param name="revision">
    /// The directory revision observed before replacing the key.
    /// </param>
    Task RefreshAsync(
        SourceId source,
        ServiceKey? replacement,
        CancellationToken cancellationToken,
        long? revision = null);

    /// <summary>
    /// Sets the in-flight call ceiling.
    /// </summary>
    /// <param name="source">
    /// The service.
    /// </param>
    /// <param name="limit">
    /// Maximum concurrent calls, zero to disable.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    void Capacity(SourceId source, int limit, long? revision = null);

    /// <summary>
    /// Suspends or resumes a destination.
    /// </summary>
    /// <param name="source">
    /// The service.
    /// </param>
    /// <param name="disabled">
    /// Whether agent use is blocked.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    void Disable(SourceId source, bool disabled, long? revision = null);

    /// <summary>
    /// Removes a destination, its key, catalog and grants.
    /// </summary>
    /// <param name="source">
    /// The service.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    void Disconnect(SourceId source, long? revision = null);

    /// <summary>
    /// Discovers pending changes without committing them.
    /// </summary>
    /// <param name="source">
    /// The service.
    /// </param>
    /// <param name="cancellationToken">
    /// The cancellation signal.
    /// </param>
    Task<CatalogChange[]> CompareAsync(
        SourceId source,
        CancellationToken cancellationToken);

    /// <summary>
    /// Compares or applies an explicit REST binding.
    /// </summary>
    /// <param name="service">
    /// The proposed mapping and preview revision.
    /// </param>
    /// <param name="replacement">
    /// A credential for a new source.
    /// </param>
    /// <param name="apply">
    /// Whether to commit the comparison.
    /// </param>
    CatalogChange Import(Service service, ServiceKey? replacement, bool apply);

    /// <summary>
    /// Reads the latest scheduled discovery result.
    /// </summary>
    /// <param name="source">
    /// The MCP source.
    /// </param>
    CatalogStatus Monitor(SourceId source);

    /// <summary>
    /// Sets or disables periodic comparison for a trusted MCP source.
    /// </summary>
    /// <param name="source">
    /// The MCP source.
    /// </param>
    /// <param name="minutes">
    /// The interval in minutes, or zero to stop.
    /// </param>
    /// <param name="revision">
    /// The directory revision seen by the editor, if supplied.
    /// </param>
    /// <param name="expectedMinutes">
    /// The interval shown when editing began, if supplied.
    /// </param>
    void Schedule(
        SourceId source,
        int minutes,
        long? revision = null,
        int? expectedMinutes = null);

    /// <summary>
    /// Compares one due source without changing the catalog.
    /// </summary>
    /// <param name="token">
    /// Signals host shutdown.
    /// </param>
    Task<bool> CheckNextAsync(CancellationToken token);

    /// <summary>
    /// Checks a fresh discovery before applying a reviewed catalog.
    /// </summary>
    /// <param name="source">
    /// The MCP source.
    /// </param>
    /// <param name="confirmation">
    /// The prior fingerprint to apply, or null to preview.
    /// </param>
    /// <param name="token">
    /// Signals caller cancellation.
    /// </param>
    Task<CatalogReview> ReviewCatalogAsync(
        SourceId source,
        string? confirmation,
        CancellationToken token);
}
