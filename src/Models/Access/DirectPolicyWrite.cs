using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Checks a direct change against the policy held by the writer.
/// </summary>
/// <param name="Condition">
/// The editor's precondition, absent for legacy upserts.
/// </param>
/// <param name="Projection">
/// Selected output fields, or a default array to retain existing fields.
/// </param>
/// <param name="Schema">
/// The schema used to validate an incoming grant.
/// </param>
public sealed record DirectPolicyWrite(
    PolicyCondition? Condition,
    ImmutableArray<ParameterName> Projection = default,
    string? Schema = null)
{
    /// <summary>
    /// Rejects stale edits and skips saves that leave permissions unchanged.
    /// </summary>
    /// <param name="state">
    /// The current workspace inside the write transaction.
    /// </param>
    /// <param name="edit">
    /// The single requested policy change.
    /// </param>
    public bool RequiresWrite(PolicyWorkspace state, PolicyEdit edit)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(edit);
        var point = state.Capture(edit);
        var live = point.Edit;
        var control = edit.Role == null && edit.Assignment == null;
        if (Condition is { } expected)
        {
            if (expected.Revision != state.Directory.Revision)
                throw new ConflictException(
                    "Policy changed. Refresh and review the current settings.");
            if (expected.Create && (control || !edit.Enabled || live.Enabled))
                throw new ConflictException(
                    "This permission already exists. Open Edit to change it.");
            var missing = control ? point.Registration == null : !live.Enabled;
            if (!expected.Create && missing)
                throw new ConflictException(
                    "This target no longer exists. Refresh and review access.");
        }

        edit.ValidateDeadline(state.Directory.AsOf);
        if (control)
        {
            if (point.Registration == null)
                throw new ConflictException("Unknown tool.");
            if (Projection.IsDefault)
                return live.Enabled != edit.Enabled;
            if (state.Directory.Services.Any(s =>
                s.Id == edit.Tool!.Source && s.Binding != null))
                throw new ConflictException(
                    "Reimport the operation to change selected fields.");
            return live.Enabled != edit.Enabled ||
                point.Projection is not { } fields || !fields.SequenceEqual(Projection);
        }

        if (!edit.Enabled)
            return live.Enabled;
        if (Schema != null && !state.Directory.Tools.Any(t =>
            t.Id == edit.Tool && t.Schema == Schema))
            throw new ConflictException("The tool changed. Review it again.");
        if (!live.Enabled)
            return true;
        if (edit.Assignment != null)
            return live.Assignment!.Expires != edit.Assignment.Expires;
        return live.Expires != edit.Expires ||
            (edit.Origin != null && edit.Origin != live.Origin) ||
            !ParameterRule.Equivalent(live.Rules, edit.Rules);
    }
}
