using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Explains a local deviation from a pinned role.
/// </summary>
/// <param name="Kind">
/// The classification relative to the baseline.
/// </param>
/// <param name="Expected">
/// The pinned grant, if present.
/// </param>
/// <param name="Observed">
/// The live grant or removal.
/// </param>
/// <param name="Review">
/// The current approval setting if registered.
/// </param>
/// <param name="Projection">
/// The current output fields.
/// </param>
/// <param name="Revision">
/// The latest explicit change to this grant or control.
/// </param>
public sealed record RoleDifference(
    string Kind,
    BaselineEntry? Expected,
    PolicyPoint Observed,
    bool? Review,
    ImmutableArray<string> Projection,
    long Revision)
{

    /// <summary>
    /// Gets the retained author of the change, if available.
    /// </summary>
    public string? Actor { get; init; }

    /// <summary>
    /// Gets the exception matching this baseline and the observed grant.
    /// </summary>
    public DriftException? Exception { get; init; }

    /// <summary>
    /// Gets whether the difference permits an explicit tested correction.
    /// </summary>
    public bool CanCorrect => Exception == null &&
        Kind is "Added" or "Broadened" or "Narrowed";
}
