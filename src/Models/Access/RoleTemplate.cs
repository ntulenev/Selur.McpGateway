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

    private static void ValidateTargets(ImmutableArray<string> tools)
    {
        if (tools.IsDefaultOrEmpty || tools.Length > MAX_GRANTS || tools.Distinct().Count() != tools.Length)
            throw new ArgumentException("Select between one and 32 distinct tools.");
    }

    private const int FORMAT = 1;
    private const int MAX_GRANTS = 32;
}
