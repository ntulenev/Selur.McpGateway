using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a proposal reference.
/// </summary>
/// <param name="Id">
/// The saved proposal.
/// </param>
/// <param name="Version">
/// The version compared.
/// </param>
/// <param name="Author">
/// The author whose submitted version requires a peer.
/// </param>
public sealed record ProposalReferenceResponse(
    Guid Id,
    long Version,
    string? Author)
{
    /// <summary>
    /// Maps the proposal reference to the operator API.
    /// </summary>
    /// <param name="item">
    /// The proposal reference to return.
    /// </param>
    public static ProposalReferenceResponse From(ProposalReference item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Id.Value,
            item.Version,
            item.Author);
    }
}
