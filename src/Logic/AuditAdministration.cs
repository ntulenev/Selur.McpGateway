using System.Collections.Immutable;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Queries call evidence and reconciles uncertain dispatches.
/// </summary>
public sealed class AuditAdministration : IAuditAdministration
{
    /// <summary>
    /// Sets up call investigation, service metrics and access reviews.
    /// </summary>
    /// <param name="audit">
    /// Stores call history, correlation data and investigation findings.
    /// </param>
    /// <param name="directory">
    /// Resolves the current service registration for a remote lookup.
    /// </param>
    /// <param name="secrets">
    /// Supplies the credential for the selected upstream service.
    /// </param>
    /// <param name="servers">
    /// Retrieves the upstream evidence for a correlated call.
    /// </param>
    /// <param name="reports">
    /// Reads policy changes and usage evidence for permission reviews.
    /// </param>
    public AuditAdministration(
        IAuditTrail audit,
        IRegistry directory,
        ISecretStore secrets,
        IToolServer servers,
        IAccessReportReader reports)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(servers);
        ArgumentNullException.ThrowIfNull(reports);
        _audit = audit;
        _directory = directory;
        _secrets = secrets;
        _servers = servers;
        _reports = reports;
    }

    /// <inheritdoc/>
    public ImmutableArray<CallRecord> History() => _audit.History();

    /// <inheritdoc/>
    public ImmutableArray<Change> Changes() => _reports.Changes();

    /// <inheritdoc/>
    public ImmutableArray<CallRecord> Search(
        long? before,
        string? query,
        bool unresolved = false) =>
        _audit.Search(before, query, unresolved);

    /// <inheritdoc/>
    public ImmutableArray<ServiceMetric> Metrics() => _audit.Metrics();

    /// <inheritdoc/>
    public Timeline Timeline(string correlation) => _audit.Timeline(correlation);

    /// <inheritdoc/>
    public void RecordFinding(
        string correlation,
        FindingOutcome result,
        EvidenceReference evidence) =>
        _audit.RecordFinding(correlation, result, evidence);

    /// <inheritdoc/>
    public Task<FindingOutcome> LookupAsync(string correlation, CancellationToken token)
    {
        var binding = _audit.LookupBinding(correlation);
        var service = _directory.Read().Services.SingleOrDefault(s =>
            s.BindingId == binding && !s.Disabled && s.Binding?.Writes == true)
            ?? throw new ConflictException(
                "Original mapping unavailable. Investigate directly at the destination.");
        return _servers.LookupAsync(service, _secrets.Get(service), correlation, token);
    }

    /// <inheritdoc/>
    public AccessReport AccessReview(int days) => _reports.AccessReview(days);

    private readonly IAuditTrail _audit;
    private readonly IRegistry _directory;
    private readonly ISecretStore _secrets;
    private readonly IToolServer _servers;
    private readonly IAccessReportReader _reports;
}
