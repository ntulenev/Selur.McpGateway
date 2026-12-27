using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a correction.
/// </summary>
/// <param name="Name">
/// The baseline name.
/// </param>
/// <param name="Version">
/// The baseline version.
/// </param>
/// <param name="Observed">
/// The grant version accepted for comparison.
/// </param>
public sealed record CorrectionResponse(
    string Name,
    long Version,
    PolicyPointResponse Observed)
{
    /// <summary>
    /// Maps the correction to the operator API.
    /// </summary>
    /// <param name="item">
    /// The correction to return.
    /// </param>
    public static CorrectionResponse From(Correction item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Name,
            item.Version,
            PolicyPointResponse.From(item.Observed));
    }
}
