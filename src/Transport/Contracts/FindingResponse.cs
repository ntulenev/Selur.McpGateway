using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a finding.
/// </summary>
/// <param name="At">
/// The observation timestamp.
/// </param>
/// <param name="Actor">
/// The authenticated operator.
/// </param>
/// <param name="Result">
/// The observed effect.
/// </param>
/// <param name="Evidence">
/// A short case reference.
/// </param>
public sealed record FindingResponse(
    string At,
    string Actor,
    string Result,
    string Evidence)
{
    /// <summary>
    /// Maps the finding to the operator API.
    /// </summary>
    /// <param name="item">
    /// The finding to return.
    /// </param>
    public static FindingResponse From(Finding item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.At,
            item.Actor,
            item.Result.Value,
            item.Evidence.Value);
    }
}
