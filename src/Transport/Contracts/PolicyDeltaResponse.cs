using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a policy delta.
/// </summary>
/// <param name="Before">
/// The value before the transaction.
/// </param>
/// <param name="After">
/// The value committed with the revision.
/// </param>
public sealed record PolicyDeltaResponse(
    PolicyPointResponse Before,
    PolicyPointResponse After)
{
    /// <summary>
    /// Maps the policy delta to the operator API.
    /// </summary>
    /// <param name="item">
    /// The policy delta to return.
    /// </param>
    public static PolicyDeltaResponse From(PolicyDelta item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            PolicyPointResponse.From(item.Before),
            PolicyPointResponse.From(item.After))
        {
            SupportsReversal = item.SupportsReversal()
        };
    }

    /// <summary>
    /// Indicates that at least one setting is eligible for a reverse comparison.
    /// </summary>
    public bool SupportsReversal { get; init; }
}
