namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes one unexpired assignment or grant.
/// </summary>
/// <param name="Kind">
/// The kind of access being reviewed.
/// </param>
/// <param name="Version">
/// The opaque identity of this policy version.
/// </param>
/// <param name="Target">
/// The role and scope of the access.
/// </param>
/// <param name="Expires">
/// The current exclusive deadline.
/// </param>
/// <param name="Effective">
/// Whether this version participates in any effective binding.
/// </param>
/// <param name="Usage">
/// Usage attributed solely to this version.
/// </param>
public sealed record ReviewEntry(
    string Kind,
    PermissionVersion Version,
    string Target,
    DateTimeOffset? Expires,
    bool Effective,
    AccessUse Usage);
