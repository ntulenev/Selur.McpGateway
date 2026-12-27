using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Reads policy values and registration identities at a common revision.
/// </summary>
/// <param name="Directory">
/// The directory used for comparisons.
/// </param>
/// <param name="Identities">
/// Durable registrations and control versions.
/// </param>
/// <param name="Generations">
/// The latest explicit revisions by target.
/// </param>
public sealed record PolicyWorkspace(
    DirectorySnapshot Directory,
    ImmutableDictionary<string, string> Identities,
    ImmutableDictionary<string, long> Generations)
{
    /// <summary>
    /// Captures an existing or absent permission without applying the requested edit.
    /// </summary>
    /// <param name="target">
    /// The membership, grant or approval setting to inspect.
    /// </param>
    public PolicyPoint Capture(PolicyEdit target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var generation = Generations.GetValueOrDefault(target.Key);
        if (target.Assignment is { } member)
        {
            var current = Directory.Assignments.SingleOrDefault(a => a.Agent == member.Agent &&
                a.Role == member.Role && a.Project == member.Project);
            var edit = new PolicyEdit(current ?? new(member.Agent, member.Role, member.Project),
                null, null, [], null, current != null);
            return new(edit, Identities.GetValueOrDefault("agent/" + member.Agent.Value), current?.Version, generation, null);
        }
        var tool = Directory.Tools.SingleOrDefault(t => t.Id == target.Tool);
        var qualified = target.Tool!.Qualified;
        var registration = Identities.GetValueOrDefault("tool/" + qualified);
        var controls = Identities.GetValueOrDefault("controls/" + qualified);
        if (target.Role == null)
            return new(new(null, target.Tool, null, [], null, tool?.Review == true), registration, controls, generation, controls);
        var grant = Directory.Grants.SingleOrDefault(g => g.Role == target.Role && g.Tool.Id == target.Tool);
        return new(new(null, target.Tool, target.Role, grant?.Rules ?? [], grant?.Expires, grant != null) { Origin = grant?.Origin },
            registration, grant?.Version, generation, controls);
    }
}
