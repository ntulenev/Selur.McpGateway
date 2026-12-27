using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Credential-free record of a committed policy change.
/// </summary>
/// <param name="At">
/// The change time.
/// </param>
/// <param name="Actor">
/// The operator name.
/// </param>
/// <param name="Action">
/// The controlled operation.
/// </param>
/// <param name="Target">
/// The affected identifier.
/// </param>
public sealed record Change(
    DateTimeOffset At,
    string Actor,
    string Action,
    string Target)
{

    /// <summary>
    /// Gets the evidence attached to an access review publication.
    /// </summary>
    public ReviewEvidence? Review { get; init; }
}
