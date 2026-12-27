using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Lists drift for one pinned version at one live policy revision.
/// </summary>
/// <param name="Baseline">
/// The pinned role.
/// </param>
/// <param name="Revision">
/// The live policy revision.
/// </param>
/// <param name="Current">
/// Whether this version is the latest baseline.
/// </param>
/// <param name="Differences">
/// Observed local deviations.
/// </param>
public sealed record RoleComparison(
    RoleBaseline Baseline,
    long Revision,
    bool Current,
    ImmutableArray<RoleDifference> Differences)
{

    /// <summary>
    /// Selects compatible explicit corrections from the live report.
    /// </summary>
    /// <param name="revision">
    /// The live revision inspected by the operator.
    /// </param>
    /// <param name="keys">
    /// The chosen policy targets.
    /// </param>
    public ImmutableArray<PolicyEdit> Select(long revision, ImmutableArray<string> keys)
    {
        if (!Current || Revision != revision)
            throw new ConflictException("Compare the current baseline again.");
        if (keys.IsDefaultOrEmpty || keys.Length > PolicyDraft.MAX_EDITS ||
            keys.Distinct().Count() != keys.Length)
            throw new ArgumentException("Select up to 32 changes.");
        var edits = ImmutableArray.CreateBuilder<PolicyEdit>();
        foreach (var key in keys)
        {
            var diff = Differences.SingleOrDefault(d =>
                d.Observed.Edit.Key == key && d.CanCorrect)
                ?? throw new ConflictException(
                    "A selected change is unavailable or requires manual review.");
            var edit = diff.Expected?.Point.Edit ??
                diff.Observed.Edit with { Enabled = false, Origin = null };
            edits.Add(edit with
            {
                Correction = new(Baseline.Name,
                Baseline.Version, diff.Observed)
            });
        }
        return edits.ToImmutable();
    }
}
