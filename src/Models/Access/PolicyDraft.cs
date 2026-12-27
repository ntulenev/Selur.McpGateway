using System.Collections.Immutable;

using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Keeps the reviewed snapshots and the inverse edits together.
/// </summary>
/// <param name="Before">
/// The base revision.
/// </param>
/// <param name="After">
/// The proposed revision.
/// </param>
/// <param name="Edits">
/// Changes in the reviewed order.
/// </param>
/// <param name="Inverse">
/// The undo proposal in reverse order.
/// </param>
/// <param name="Preview">
/// The exact comparison shown to the operator.
/// </param>
public sealed record PolicyDraft(
    DirectorySnapshot Before,
    DirectorySnapshot After,
    ImmutableArray<PolicyEdit> Edits,
    ImmutableArray<PolicyEdit> Inverse,
    PolicyPreview Preview)
{
    /// <summary>
    /// Compares complete effective grants at a single instant.
    /// </summary>
    /// <param name="state">
    /// The base revision.
    /// </param>
    /// <param name="edits">
    /// The ordered changes.
    /// </param>
    /// <param name="pending">
    /// Pending or approved operations to invalidate.
    /// </param>
    public static PolicyDraft Create(DirectorySnapshot state, ImmutableArray<PolicyEdit> edits, ImmutableArray<Approval> pending)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (edits.IsDefaultOrEmpty || edits.Length > MAX_EDITS || edits.Select(e => e.Target).Distinct().Count() != edits.Length)
        {
            throw new ArgumentException("Stage up to 32 distinct policy targets.");
        }
        var next = state;
        var inverse = ImmutableArray.CreateBuilder<PolicyEdit>();
        foreach (var edit in edits)
        {
            var applied = edit.Apply(next);
            inverse.Insert(0, applied.Reverse);
            next = applied.Directory;
        }
        var before = Access(state);
        var after = Access(next);
        var impacts = before.Keys.Union(after.Keys).Order(StringComparer.Ordinal)
            .Where(k => before.GetValueOrDefault(k) != after.GetValueOrDefault(k))
            .Select(k => (!before.ContainsKey(k) ? "Gains" : !after.ContainsKey(k) ? "Loses" : "Changes") + " · " + k);
        var until = new[] { state, next }.SelectMany(d => d.Assignments.Select(a => a.Expires)
            .Concat(d.Grants.Select(g => g.Expires))).Concat(pending.Select(a => (DateTimeOffset?)a.Expires))
            .Where(t => t > state.AsOf).Append(state.AsOf.AddMinutes(REVIEW_MINUTES)).Min()!.Value;
        return new(state, next, edits, inverse.ToImmutable(), new(Guid.NewGuid(),
            [.. edits.Select(e => e.Summary)],
            [.. impacts], [.. pending.Select(p => p.Id)], until));
    }

    private static Dictionary<string, string> Access(DirectorySnapshot state) =>
        state.Agents.SelectMany(agent => state.Effective(agent))
            .GroupBy(pair => $"{pair.Assignment.Agent.Value} / {pair.Assignment.Project.Value} / {pair.Grant.Tool.Id.Qualified}")
            .ToDictionary(g => g.Key, g => System.Text.Json.JsonSerializer.Serialize(g
                .OrderBy(x => x.Grant.Role.Value, StringComparer.Ordinal)
                .Select(x => new { x.Grant.Role, x.Grant.Rules, x.Grant.Tool.Review, x.Grant.Expires, End = x.Assignment.Expires })));

    /// <summary>
    /// Limits the number of distinct targets per comparison.
    /// </summary>
    internal const int MAX_EDITS = 32;
    private const int REVIEW_MINUTES = 10;
}
