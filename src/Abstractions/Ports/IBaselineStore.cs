using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Persists pinned role versions and local exceptions.
/// </summary>
public interface IBaselineStore
{
    /// <summary>
    /// Lists baseline versions in descending order.
    /// </summary>
    ImmutableArray<BaselineVersion> Baselines();

    /// <summary>
    /// Pins a local role or explicitly replaces its latest pinned version.
    /// </summary>
    /// <param name="name">
    /// The baseline identifier.
    /// </param>
    /// <param name="role">
    /// The local role.
    /// </param>
    /// <param name="revision">
    /// The reviewed policy revision.
    /// </param>
    /// <param name="replace">
    /// The version confirmed for replacement, or zero to create.
    /// </param>
    RoleBaseline Pin(string name, RoleId role, long revision, long replace);

    /// <summary>
    /// Compares a retained version with the live directory.
    /// </summary>
    /// <param name="name">
    /// The baseline identifier.
    /// </param>
    /// <param name="version">
    /// The pinned version.
    /// </param>
    RoleComparison CompareRole(string name, long version);

    /// <summary>
    /// Defers review of one observed difference.
    /// </summary>
    /// <param name="name">
    /// The baseline name.
    /// </param>
    /// <param name="version">
    /// The pinned version.
    /// </param>
    /// <param name="revision">
    /// The inspected policy revision.
    /// </param>
    /// <param name="key">
    /// The exact permission key.
    /// </param>
    /// <param name="reason">
    /// The selected reason code.
    /// </param>
    /// <param name="until">
    /// The UTC deadline.
    /// </param>
    void Except(
        string name,
        long version,
        long revision,
        string key,
        string reason,
        DateTimeOffset until);
}
