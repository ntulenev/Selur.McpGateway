using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Identifies the saved state of one permission, including an absent target.
/// </summary>
/// <param name="Edit">
/// An edit that would produce this value.
/// </param>
/// <param name="Registration">
/// The agent or catalog entry identity.
/// </param>
/// <param name="Version">
/// The matched assignment, grant or review control version.
/// </param>
/// <param name="Generation">
/// The last explicit edit, including removal.
/// </param>
/// <param name="Controls">
/// The version of the tool controls affecting this permission.
/// </param>
public sealed record PolicyPoint(
    PolicyEdit Edit,
    RegistrationId? Registration,
    PermissionVersion? Version,
    long Generation,
    ControlVersion? Controls)
{

    /// <summary>
    /// Gets the selected output fields for a control change, if recorded.
    /// </summary>
    public ImmutableArray<ParameterName>? Projection { get; init; }

    /// <summary>
    /// Checks identity and version equality, including removed and re-created targets.
    /// </summary>
    /// <param name="current">
    /// The current observation for this target.
    /// </param>
    public bool Matches(PolicyPoint current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return Registration != null && Registration == current.Registration &&
            Edit.Key == current.Edit.Key &&
            Version == current.Version && Generation == current.Generation &&
                Controls == current.Controls;
    }

    /// <summary>
    /// Gets whether output uses trusted text, or null if the mode was not recorded.
    /// </summary>
    public bool? TrustedText { get; init; }
}
