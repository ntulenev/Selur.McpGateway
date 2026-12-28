using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Persists dispatch intent and final outcomes.
/// </summary>
public interface IAuditTrail
{
    /// <summary>
    /// Records a denial or a pending dispatch.
    /// </summary>
    /// <param name="entry">
    /// The completed attempt.
    /// </param>
    void Append(CallRecord entry);

    /// <summary>
    /// Reads recent calls in reverse chronological order.
    /// </summary>
    ImmutableArray<CallRecord> History();

    /// <summary>
    /// Finalizes a previously recorded dispatch.
    /// </summary>
    /// <param name="correlation">
    /// The pending call.
    /// </param>
    /// <param name="outcome">
    /// The safe result category.
    /// </param>
    /// <param name="duration">
    /// The elapsed time.
    /// </param>
    void Finish(string correlation, string outcome, TimeSpan duration);

    /// <summary>
    /// Records intent and consumes any required approval before dispatch.
    /// </summary>
    /// <param name="entry">
    /// The pending call.
    /// </param>
    /// <param name="intent">
    /// The complete policy binding.
    /// </param>
    string? Reserve(CallRecord entry, DispatchIntent intent);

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
    /// Removes resolved history before the cutoff.
    /// </summary>
    /// <param name="cutoff">
    /// Exclusive retention boundary.
    /// </param>
    int Purge(DateTimeOffset cutoff);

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
    /// Locates an unresolved operation within its lookup window.
    /// </summary>
    /// <param name="correlation">
    /// The exact persisted dispatch reference.
    /// </param>
    string LookupBinding(string correlation);
}
