using System.Collections.Immutable;

using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Pairs a retained change summary with available administrator evidence.
/// </summary>
/// <param name="Revision">
/// The committed revision.
/// </param>
/// <param name="Summary">
/// The actor, timestamp, action and retained review.
/// </param>
/// <param name="Changes">
/// Versioned edits or an empty list for summary-only entries.
/// </param>
public sealed record PolicyRevision(
    long Revision,
    Change Summary,
    ImmutableArray<PolicyDelta> Changes)
{

    /// <summary>
    /// Builds inverse edits for selected targets that have not changed since publication.
    /// </summary>
    /// <param name="live">
    /// The current policy and identity snapshot.
    /// </param>
    /// <param name="keys">
    /// The selected keys in this revision.
    /// </param>
    public ImmutableArray<PolicyEdit> Reverse(
        PolicyWorkspace live,
        ImmutableArray<string> keys)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (keys.IsDefaultOrEmpty || keys.Length > PolicyDraft.MAX_EDITS ||
            keys.Distinct().Count() != keys.Length)
            throw new ArgumentException("Select up to 32 targets.");
        var edits = ImmutableArray.CreateBuilder<PolicyEdit>();
        foreach (var key in keys)
        {
            var change = Changes.SingleOrDefault(c => c.After.Edit.Key == key)
                ?? throw new ConflictException("No retained details for this target.");
            if (!change.SupportsReversal())
                throw new ConflictException(
                    "Approval was unchanged. Edit output settings separately.");
            var edit = change.Before.Edit;
            if (!change.After.Matches(live.Capture(edit)))
                throw new ConflictException(
                    $"Changed target · {edit.Target}. Review the current policy.");
            if (edit.Enabled &&
                (edit.Expires ?? edit.Assignment?.Expires) <= live.Directory.AsOf)
                throw new ConflictException($"Expired permission · {edit.Target}.");
            edits.Add(edit);
        }
        return edits.ToImmutable();
    }
}
