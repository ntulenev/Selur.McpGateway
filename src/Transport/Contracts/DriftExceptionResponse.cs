using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a drift exception.
/// </summary>
/// <param name="Owner">
/// The accountable administrator.
/// </param>
/// <param name="Reason">
/// The selected reason code.
/// </param>
/// <param name="Until">
/// The exclusive UTC review deadline.
/// </param>
/// <param name="Observed">
/// The exact local permission accepted temporarily.
/// </param>
public sealed record DriftExceptionResponse(
    string Owner,
    string Reason,
    DateTimeOffset Until,
    PolicyPointResponse Observed)
{
    /// <summary>
    /// Maps the drift exception to the operator API.
    /// </summary>
    /// <param name="item">
    /// The drift exception to return.
    /// </param>
    public static DriftExceptionResponse From(DriftException item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Owner,
            item.Reason,
            item.Until,
            PolicyPointResponse.From(item.Observed));
    }
}
