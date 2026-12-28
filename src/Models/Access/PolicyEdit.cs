using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Stages a role assignment, grant or review requirement.
/// </summary>
/// <param name="Assignment">
/// The target membership for an assignment edit.
/// </param>
/// <param name="Tool">
/// The registered tool for a grant or review edit.
/// </param>
/// <param name="Role">
/// The receiving role for a grant.
/// </param>
/// <param name="Rules">
/// The exact field restrictions.
/// </param>
/// <param name="Expires">
/// An optional grant deadline.
/// </param>
/// <param name="Enabled">
/// Whether to enable the permission or requirement.
/// </param>
public sealed record PolicyEdit(
    Assignment? Assignment,
    ToolId? Tool,
    RoleId? Role,
    ImmutableArray<ParameterRule> Rules,
    DateTimeOffset? Expires,
    bool Enabled)
{
    /// <summary>
    /// Summarizes the proposed change for administrator review.
    /// </summary>
    public string Summary
    {
        get
        {
            var expiry = Assignment?.Expires ?? Expires;
            var details = Role == null ? "" : string.Join(", ", Rules.Select(rule =>
                rule.Name.Value + " = " + (rule.Values.IsEmpty
                    ? "any scalar"
                    : System.Text.Json.JsonSerializer.Serialize(rule.Values))));
            return (Enabled ? "Enable " : "Disable ") + Target +
                (Enabled && expiry != null ? $" until {expiry:O}" : "") +
                (Enabled && details.Length > 0 ? " · " + details : "");
        }
    }

    /// <summary>
    /// Identifies the affected object without disclosing field values.
    /// </summary>
    public string Target =>
        Assignment is { } a ? $"{a.Agent.Value}/{a.Role.Value}/{a.Project.Value}" :
        Role == null ? $"review/{Tool!.Qualified}" : $"{Role.Value}/{Tool!.Qualified}";

    /// <summary>
    /// Builds the proposed snapshot and inverse. An unchanged target returns
    /// the original snapshot.
    /// </summary>
    /// <param name="state">
    /// The current immutable directory.
    /// </param>
    public (DirectorySnapshot Directory,
        PolicyEdit Reverse) Apply(DirectorySnapshot state)
    {
        ArgumentNullException.ThrowIfNull(state);
        ValidateDeadline(state.AsOf);
        if (Assignment is { } member)
        {
            if (!state.Agents.Contains(member.Agent) || Tool != null || Role != null)
            {
                throw new ConflictException("Check the membership.");
            }
            var old = state.Assignments.SingleOrDefault(a => a.Agent == member.Agent &&
                a.Role == member.Role && a.Project == member.Project);
            if (Enabled ? old != null && member.Expires == old.Expires : old == null)
                return (state, this);
            var remaining = state.Assignments.Where(a => a != old).ToImmutableArray();
            return (state with
            {
                Assignments =
                Enabled ? remaining.Add(member) : remaining
            },
                this with
                {
                    Assignment = old ?? member,
                    Enabled = old != null && !(old.Expires <= state.AsOf)
                });
        }
        var tool = state.Tools.SingleOrDefault(t => t.Id == Tool && t.Supported)
            ?? throw new ConflictException("Check the catalog.");
        if (Role == null)
        {
            if (tool.MandatoryReview && !Enabled)
            {
                throw new ConflictException("This operation always requires review.");
            }
            if (tool.Review == Enabled)
                return (state, this);
            var updated = tool with { Review = Enabled };
            return (state with
            {
                Tools = state.Tools.Replace(tool, updated),
                Grants = [.. state.Grants.Select(g => g.Tool.Id == tool.Id ?
                    new Grant(g.Role, updated, g.Rules, fromStorage: true)
                    {
                        Expires = g.Expires,
                        Origin = g.Origin,
                        Version = g.Version
                    } : g)]
            }, this with { Enabled = tool.Review });
        }
        var existing = state.Grants.SingleOrDefault(g =>
            g.Role == Role && g.Tool.Id == Tool);
        if (!Enabled && existing == null)
            return (state, this);
        var grants = state.Grants.Where(g => g != existing).ToImmutableArray();
        if (Enabled)
        {
            var replacement = new Grant(Role, tool, Rules) { Expires = Expires, Origin = Origin };
            if (existing != null && existing.Expires == Expires &&
                (Origin == null || Origin == existing.Origin) &&
                ParameterRule.Equivalent(existing.Rules, Rules))
                return (state, this);
            grants = grants.Add(replacement);
        }
        return (state with { Grants = grants }, this with
        {
            Correction = null,
            Origin = existing?.Origin,
            Rules = existing?.Rules ?? [],
            Expires = existing?.Expires,
            Enabled = existing != null && !(existing.Expires <= state.AsOf)
        });
    }

    /// <summary>
    /// Distinguishes approval settings from grants to a role named review.
    /// </summary>
    public string Key => (Assignment != null ? "membership/" :
        Role == null ? "control/" : "grant/") + Target;

    /// <summary>
    /// Gets the original qualified tool name for a mapped template.
    /// </summary>
    public string? Origin { get; init; }

    /// <summary>
    /// Gets the local observations required for a corrective publication.
    /// </summary>
    public Correction? Correction { get; init; }

    /// <summary>
    /// Checks active grant and assignment deadlines at storage precision.
    /// </summary>
    /// <param name="now">
    /// The time of the comparison or the committing transaction.
    /// </param>
    public void ValidateDeadline(DateTimeOffset now)
    {
        if (!Enabled)
            return;
        PermissionDeadline.Validate(Expires, now);
        PermissionDeadline.Validate(Assignment?.Expires, now);
    }
}
