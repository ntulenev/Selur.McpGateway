using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Reads policy values and registration identities at a common revision.
/// </summary>
/// <param name="Directory">
/// The directory used for comparisons.
/// </param>
/// <param name="Registrations">
/// Durable identities of registered agents and tools.
/// </param>
/// <param name="Controls">
/// Tool control versions indexed by qualified name.
/// </param>
/// <param name="Generations">
/// The latest explicit revisions by target.
/// </param>
public sealed record PolicyWorkspace(
    DirectorySnapshot Directory,
    ImmutableDictionary<string, RegistrationId> Registrations,
    ImmutableDictionary<string, ControlVersion> Controls,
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
            var current = Directory.Assignments
                .SingleOrDefault(a => a.Agent == member.Agent &&
                a.Role == member.Role && a.Project == member.Project);
            var edit = new PolicyEdit(current ??
                new(member.Agent, member.Role, member.Project),
                null, null, [], null, current != null);
            var agent = Registrations.GetValueOrDefault("agent/" + member.Agent.Value);
            return new(edit, agent, current?.Version, generation, null);
        }
        var tool = Directory.Tools.SingleOrDefault(t => t.Id == target.Tool);
        var qualified = target.Tool!.Qualified;
        var registration = Registrations.GetValueOrDefault("tool/" + qualified);
        var controls = Controls.GetValueOrDefault(qualified);
        if (target.Role == null)
        {
            var binding = Directory.Services
                .SingleOrDefault(s => s.Id == target.Tool.Source)?.Binding;
            return new(new(null, target.Tool, null, [], null, tool?.Review == true),
                registration, VersionOf(controls?.Value), generation, controls)
            {
                Projection = binding == null ? tool?.Projection :
                    [.. binding.Fields.Select(field => new ParameterName(field))],
                TrustedText = tool == null ? null :
                    binding == null && tool.Projection.IsEmpty
            };
        }
        var grant = Directory.Grants.SingleOrDefault(g =>
            g.Role == target.Role && g.Tool.Id == target.Tool);
        var permission = new PolicyEdit(null,
            target.Tool, target.Role, grant?.Rules ?? [],
            grant?.Expires, grant != null)
        { Origin = grant?.Origin };
        return new(permission, registration, grant?.Version, generation, controls);
    }

    private static PermissionVersion? VersionOf(string? value) =>
        value == null ? null : new(value);
}
