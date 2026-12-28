using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Application;

/// <summary>
/// Queries call evidence and reconciles uncertain dispatches.
/// </summary>
public interface IAuditAdministration
{
    /// <summary>
    /// Reads recent calls in reverse chronological order.
    /// </summary>
    ImmutableArray<CallRecord> History();

    /// <summary>
    /// Returns the latest policy changes.
    /// </summary>
    ImmutableArray<Change> Changes();

    /// <summary>
    /// Finds an older page by safe metadata.
    /// </summary>
    /// <param name="before">
    /// Exclusive cursor, null for the newest page.
    /// </param>
    /// <param name="query">
    /// Optional agent, tool or reference fragment.
    /// </param>
    /// <param name="unresolved">
    /// Restrict the page to dispatches requiring investigation.
    /// </param>
    ImmutableArray<CallRecord> Search(
        long? before,
        string? query,
        bool unresolved = false);

    /// <summary>
    /// Summarizes retained service dispatches.
    /// </summary>
    ImmutableArray<ServiceMetric> Metrics();

    /// <summary>
    /// Reads the evidence associated with an attempt.
    /// </summary>
    /// <param name="correlation">
    /// The exact audit reference.
    /// </param>
    Timeline Timeline(string correlation);

    /// <summary>
    /// Appends a finding to an unresolved dispatch.
    /// </summary>
    /// <param name="correlation">
    /// The exact audit reference.
    /// </param>
    /// <param name="result">
    /// The observed effect.
    /// </param>
    /// <param name="evidence">
    /// A case identifier without payloads.
    /// </param>
    void RecordFinding(
        string correlation,
        FindingOutcome result,
        EvidenceReference evidence);

    /// <summary>
    /// Checks an uncertain REST write at the original destination.
    /// </summary>
    /// <param name="correlation">
    /// The persisted operation reference.
    /// </param>
    /// <param name="token">
    /// Signals caller cancellation.
    /// </param>
    Task<FindingOutcome> LookupAsync(string correlation, CancellationToken token);

    /// <summary>
    /// Lists standing access and its attributed dispatch history.
    /// </summary>
    /// <param name="days">
    /// The rolling period in days, from one to 365.
    /// </param>
    AccessReport AccessReview(int days);
}
