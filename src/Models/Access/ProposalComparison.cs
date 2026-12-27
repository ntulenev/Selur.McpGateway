using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Compares saved intent with current target versions.
/// </summary>
/// <param name="Proposal">
/// The saved proposal.
/// </param>
/// <param name="Revision">
/// The live policy revision.
/// </param>
/// <param name="Current">
/// The current values in proposal order.
/// </param>
/// <param name="Conflicts">
/// Targets requiring explicit resolution.
/// </param>
public sealed record ProposalComparison(
    Proposal Proposal,
    long Revision,
    ImmutableArray<PolicyPoint> Current,
    ImmutableArray<string> Conflicts)
{
    /// <summary>
    /// Inspects each original target without changing live permissions.
    /// </summary>
    /// <param name="proposal">
    /// The saved plan.
    /// </param>
    /// <param name="workspace">
    /// The current directory.
    /// </param>
    public static ProposalComparison Inspect(Proposal proposal, PolicyWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentNullException.ThrowIfNull(workspace);
        var current = proposal.Plan.Edits.Select(workspace.Capture).ToImmutableArray();
        var conflicts = proposal.Plan.Original.Where((p, index) =>
            !p.Matches(current[index])).Select(p => p.Edit.Key);
        return new(proposal, workspace.Directory.Revision, current, [.. conflicts]);
    }

    /// <summary>
    /// Selects edits only after every conflict has been explicitly resolved.
    /// </summary>
    /// <param name="revision">
    /// The policy revision the author inspected.
    /// </param>
    /// <param name="apply">
    /// Changed targets explicitly accepted.
    /// </param>
    /// <param name="omit">
    /// Targets the author wants to leave untouched.
    /// </param>
    public ImmutableArray<PolicyEdit> Resolve(
        long revision,
        ImmutableArray<string> apply,
        ImmutableArray<string> omit)
    {
        if (Revision != revision || apply.IsDefault ||
            omit.IsDefault || apply.Intersect(omit).Any())
            throw new ConflictException("Refresh and compare the latest proposal.");
        var edits = ImmutableArray.CreateBuilder<PolicyEdit>();
        for (var index = 0; index < Current.Length; index++)
        {
            var edit = Proposal.Plan.Edits[index];
            if (omit.Contains(edit.Key))
                continue;
            var original = Proposal.Plan.Original[index];
            if (original.Registration != Current[index].Registration ||
                Current[index].Registration == null ||
                original.Controls != Current[index].Controls)
                throw new ConflictException(
                    $"Registration or controls changed for {edit.Target}." +
                    " Omit it and stage a new change.");
            if (Conflicts.Contains(edit.Key) && !apply.Contains(edit.Key))
                throw new ConflictException($"Resolve the change to {edit.Target}.");
            edits.Add(edit);
        }
        if (edits.Count == 0)
            throw new ConflictException("Select at least one edit.");
        return edits.ToImmutable();
    }
}
