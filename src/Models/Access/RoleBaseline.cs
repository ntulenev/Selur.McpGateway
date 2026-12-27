using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Captures a published role at one local revision.
/// </summary>
/// <param name="Name">
/// The local baseline identifier.
/// </param>
/// <param name="Version">
/// The immutable baseline version.
/// </param>
/// <param name="Role">
/// The role under comparison.
/// </param>
/// <param name="Revision">
/// The pinned live revision.
/// </param>
/// <param name="Author">
/// The administrator who pinned the baseline.
/// </param>
/// <param name="At">
/// The pin time.
/// </param>
/// <param name="Entries">
/// All published grants of the role.
/// </param>
public sealed record RoleBaseline(
    string Name,
    long Version,
    RoleId Role,
    long Revision,
    string Author,
    DateTimeOffset At,
    ImmutableArray<BaselineEntry> Entries)
{

    /// <summary>
    /// Captures local policy without changing the live revision.
    /// </summary>
    /// <param name="workspace">
    /// The current registrations and policy.
    /// </param>
    /// <param name="name">
    /// The baseline identifier.
    /// </param>
    /// <param name="version">
    /// The new version.
    /// </param>
    /// <param name="role">
    /// The local role.
    /// </param>
    /// <param name="actor">
    /// The administrator pinning the role.
    /// </param>
    public static RoleBaseline Pin(
        PolicyWorkspace workspace,
        string name,
        long version,
        RoleId role,
        string actor)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(role);
        _ = new RoleId(name);
        var state = workspace.Directory;
        var entries =
            state.Grants.Where(g => g.Role == role).Select(g => new BaselineEntry(
            workspace.Capture(new(null, g.Tool.Id, role, [], null, true)),
            TemplateGrant.Capture(g))).ToImmutableArray();
        if (entries.IsEmpty || entries.Any(e => e.Point.Edit.Expires <= state.AsOf))
            throw new ConflictException("Pin a role with active grants only.");
        return new(name, version, role, state.Revision, actor, state.AsOf, entries);
    }

    /// <summary>
    /// Compares local grants and tool controls without requesting new catalogs.
    /// </summary>
    /// <param name="workspace">
    /// The current registered policy.
    /// </param>
    public ImmutableArray<RoleDifference> Compare(PolicyWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var state = workspace.Directory;
        var expected = Entries.ToDictionary(e => e.Point.Edit.Tool!);
        var tools = state.Tools.ToDictionary(t => t.Id);
        var current = state.Grants.Where(g => g.Role == Role).Select(g => g.Tool.Id);
        var changes = ImmutableArray.CreateBuilder<RoleDifference>();
        foreach (var id in expected.Keys.Union(current)
            .OrderBy(t => t.Qualified, StringComparer.Ordinal))
        {
            var pinned = expected.GetValueOrDefault(id);
            var point = workspace.Capture(new(null, id, Role, [], null, false));
            var tool = tools.GetValueOrDefault(id);
            var kind = Classify(pinned, point, tool, state.AsOf);
            if (kind == null)
                continue;
            var generation = Math.Max(point.Generation, workspace.Generations
                .GetValueOrDefault("control/review/" + id.Qualified));
            changes.Add(new(kind, pinned, point, tool?.Review,
                [.. tool?.Projection.Select(p => p.Value) ?? []], generation));
        }
        return changes.ToImmutable();
    }

    private static string? Classify(
        BaselineEntry? baseline,
        PolicyPoint current,
        ToolDefinition? tool,
        DateTimeOffset now)
    {
        var live = current.Edit;
        if (tool == null || !tool.Supported || current.Registration == null)
            return "Incompatible";
        if (baseline == null)
            return live.Expires <= now ? "Expired" : "Added";
        var expected = baseline.Point.Edit;
        var contract = baseline.Contract;
        if (baseline.Point.Registration != current.Registration ||
            TemplateGrant.Fingerprint(tool) != contract.SchemaSha256 ||
            contract.Review != tool.Review ||
                !contract.Projection.SequenceEqual(tool.Projection.Select(f => f.Value)))
            return "Incompatible";
        if (expected.Expires <= now || live.Expires <= now)
            return "Expired";
        if (!live.Enabled)
            return "Removed";
        var covers = Covers(live, expected);
        var covered = Covers(expected, live);
        return (covers, covered) switch
        {
            (true, true) => null,
            (true, false) => "Broadened",
            (false, true) => "Narrowed",
            _ => "Mixed"
        };
    }

    private static bool Covers(PolicyEdit left, PolicyEdit right) =>
        (left.Expires == null || left.Expires >= right.Expires) &&
            ParameterRule.Covers(left.Rules, right.Rules);
}
