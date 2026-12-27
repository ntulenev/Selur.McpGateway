using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Carries one role's selected grants between independent installations.
/// </summary>
/// <param name="Version">
/// The file format version.
/// </param>
/// <param name="Role">
/// The original role name.
/// </param>
/// <param name="Grants">
/// The selected MCP permissions.
/// </param>
public sealed record RoleTemplate(
    int Version,
    string Role,
    ImmutableArray<TemplateGrant> Grants)
{

    /// <summary>
    /// Exports a bounded selection from one local role.
    /// </summary>
    /// <param name="state">
    /// The source policy.
    /// </param>
    /// <param name="role">
    /// The source role.
    /// </param>
    /// <param name="tools">
    /// The selected qualified names.
    /// </param>
    public static RoleTemplate Export(DirectorySnapshot state, RoleId role, ImmutableArray<string> tools)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(role);
        ValidateTargets(tools);
        var grants = state.Grants.Where(g => g.Role == role && tools.Contains(g.Tool.Id.Qualified) &&
            g.Tool.Supported && !(g.Expires <= state.AsOf) && state.Services.Any(s => s.Id == g.Tool.Id.Source && s.Binding == null));
        var selected = grants.Select(TemplateGrant.Capture).OrderBy(g => g.Tool, StringComparer.Ordinal).ToImmutableArray();
        if (selected.Length != tools.Length)
            throw new ConflictException("Select only existing, unexpired MCP grants from one role.");
        return new(FORMAT, role.Value, selected);
    }

    /// <summary>
    /// Resolves every contract before staging a selected subset of changes.
    /// </summary>
    /// <param name="state">
    /// The destination snapshot.
    /// </param>
    /// <param name="role">
    /// The destination role.
    /// </param>
    /// <param name="sources">
    /// One mapping per source.
    /// </param>
    /// <param name="selected">
    /// Original qualified tool names to include.
    /// </param>
    public ImmutableArray<PolicyEdit> Import(DirectorySnapshot state, RoleId role, ImmutableArray<SourceMapping> sources,
        ImmutableArray<string> selected)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(role);
        _ = new RoleId(Role);
        if (Version != FORMAT || Grants.IsDefaultOrEmpty || Grants.Any(g => g == null || g.Tool == null) ||
            sources.IsDefaultOrEmpty || sources.Any(s => s == null) || sources.Select(s => s.From).Distinct().Count() != sources.Length)
            throw new ArgumentException("Check the template version and source mappings.");
        ValidateTargets([.. Grants.Select(g => g.Tool)]);
        ValidateTargets(selected);
        var map = sources.ToDictionary(s => new SourceId(s.From), s => new SourceId(s.To));
        var seen = new HashSet<ToolId>();
        var used = new HashSet<SourceId>();
        var edits = ImmutableArray.CreateBuilder<PolicyEdit>();
        foreach (var grant in Grants)
        {
            const int qualifiedParts = 2;
            var parts = grant.Tool.Split("__", qualifiedParts, StringSplitOptions.None);
            if (parts.Length != qualifiedParts)
                throw new ArgumentException("Use qualified tool names.");
            var from = new SourceId(parts[0]);
            used.Add(from);
            if (!map.TryGetValue(from, out var local) || !state.Services.Any(s => s.Id == local && s.Binding == null))
                throw new ConflictException($"Map {from.Value} to a registered MCP service.");
            var id = new ToolId(local, new(parts[1]));
            if (!seen.Add(id))
                throw new ConflictException($"Duplicate target {id.Qualified}.");
            var tool = state.Tools.SingleOrDefault(t => t.Id == id)
                ?? throw new ConflictException($"Missing local tool {id.Qualified}.");
            var edit = grant.Resolve(role, tool, state.AsOf);
            var prior = state.Grants.SingleOrDefault(g => g.Role == role && g.Tool.Id == id);
            if (selected.Contains(grant.Tool) && (prior == null || prior.Expires != edit.Expires ||
                !Covers(prior.Rules, edit.Rules) || !Covers(edit.Rules, prior.Rules)))
                edits.Add(edit);
        }
        if (used.Count != map.Count || selected.Except(Grants.Select(g => g.Tool)).Any())
            throw new ArgumentException("Check the selected grants and source mappings.");
        return edits.ToImmutable();
    }

    /// <summary>
    /// Checks whether every allowed argument in a second rule set remains permitted.
    /// </summary>
    /// <param name="candidate">
    /// The possibly wider rules.
    /// </param>
    /// <param name="expected">
    /// The rules to cover.
    /// </param>
    public static bool Covers(ImmutableArray<ParameterRule> candidate, ImmutableArray<ParameterRule> expected) =>
        expected.All(rule => candidate.Any(other => other.Name == rule.Name &&
            (other.Values.IsEmpty || (!rule.Values.IsEmpty && rule.Values.All(other.Values.Contains)))));

    private static void ValidateTargets(ImmutableArray<string> tools)
    {
        if (tools.IsDefaultOrEmpty || tools.Length > MAX_GRANTS || tools.Distinct().Count() != tools.Length)
            throw new ArgumentException("Select between one and 32 distinct tools.");
    }

    private const int FORMAT = 1;
    private const int MAX_GRANTS = 32;
}
