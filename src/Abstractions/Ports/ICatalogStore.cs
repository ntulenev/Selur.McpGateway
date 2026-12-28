using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Stores discovered tools, service limits and comparison schedules.
/// </summary>
public interface ICatalogStore
{
    /// <summary>
    /// Commits discovery and credentials together.
    /// </summary>
    /// <param name="service">
    /// The fixed service destination.
    /// </param>
    /// <param name="key">
    /// The verified credential.
    /// </param>
    /// <param name="tools">
    /// The latest set of advertised tools.
    /// </param>
    /// <param name="replace">
    /// Whether to refresh an existing registration.
    /// </param>
    /// <param name="compared">
    /// The suite versions included in a confirmed comparison, when applicable.
    /// </param>
    void Save(
        Service service,
        ServiceKey key,
        ImmutableArray<ToolDefinition> tools,
        bool replace,
        ImmutableArray<PolicySuite> compared = default);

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
    /// Claims one due check outside the policy revision.
    /// </summary>
    CatalogJob? ReserveComparison();

    /// <summary>
    /// Saves the latest observation if the registration is still current.
    /// </summary>
    /// <param name="job">
    /// The expected schedule and revision.
    /// </param>
    /// <param name="changes">
    /// The observed differences or null on failure.
    /// </param>
    void FinishComparison(CatalogJob job, CatalogChange[]? changes);

    /// <summary>
    /// Checks the snapshot and records MCP discovery without changing policy.
    /// </summary>
    /// <param name="service">
    /// The existing registration at the compared directory revision.
    /// </param>
    /// <param name="compared">
    /// The policy suites included in the review, if any.
    /// </param>
    void ConfirmUnchanged(
        Service service,
        ImmutableArray<PolicySuite> compared = default);
}
