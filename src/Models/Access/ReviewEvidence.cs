using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Links the proposed changes to measured use and surviving permissions.
/// </summary>
/// <param name="DraftId">
/// The draft associated with this selection.
/// </param>
/// <param name="Report">
/// Refreshed observations limited to the selected versions.
/// </param>
/// <param name="Until">
/// The proposed earlier expiry or null for removal.
/// </param>
/// <param name="Alternatives">
/// Other bindings that still cover the same inputs.
/// </param>
public sealed record ReviewEvidence(
    Guid DraftId,
    AccessReport Report,
    DateTimeOffset? Until,
    ImmutableArray<string> Alternatives)
{
    /// <summary>
    /// Identifies other roles that preserve the full argument scope.
    /// </summary>
    /// <param name="draft">
    /// The reviewed policy comparison.
    /// </param>
    /// <param name="selection">
    /// The measured permissions selected for the draft.
    /// </param>
    /// <param name="until">
    /// The proposed deadline, or null for withdrawal.
    /// </param>
    public static ReviewEvidence Compare(PolicyDraft draft, AccessReport selection, DateTimeOffset? until)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(selection);
        var selected = selection.Entries.Select(row => row.Version).ToHashSet();
        var alternatives = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var agent in draft.Before.Agents)
        {
            var surviving = draft.After.Effective(agent).ToArray();
            foreach (var (member, grant) in draft.Before.Effective(agent))
            {
                if (!selected.Contains(member.Version!) && !selected.Contains(grant.Version!))
                    continue;
                foreach (var (other, substitute) in surviving)
                {
                    if (other.Project != member.Project || other.Role == member.Role ||
                        substitute.Tool.Id != grant.Tool.Id || !Covers(substitute, grant))
                        continue;
                    var end = new[] { other.Expires, substitute.Expires }.Min();
                    if (end <= until)
                        continue;
                    var scope = $"{agent.Value}/{other.Project.Value}/{grant.Tool.Id.Qualified}";
                    alternatives.Add($"{scope} via {other.Role.Value}" + (end == null ? "" : $" until {end:O}"));
                }
            }
        }
        return new(draft.Preview.Id, selection, until, [.. alternatives]);
    }

    private static bool Covers(Grant alternative, Grant original) =>
        original.Rules.All(rule => alternative.Rules.Any(other => other.Name == rule.Name &&
            (other.Values.IsEmpty || (!rule.Values.IsEmpty && rule.Values.All(other.Values.Contains)))));
}
