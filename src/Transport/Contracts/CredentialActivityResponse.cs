using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Reports credential activity without exposing token values.
/// </summary>
/// <param name="Current">
/// The new or sole credential identifier.
/// </param>
/// <param name="CurrentUsed">
/// The last successful authentication in Unix milliseconds.
/// </param>
/// <param name="Previous">
/// The credential being retired, during overlap only.
/// </param>
/// <param name="PreviousUsed">
/// The retiring credential's last successful use.
/// </param>
/// <param name="Until">
/// The exclusive retirement deadline in Unix milliseconds.
/// </param>
public sealed record CredentialActivityResponse(
    string Current,
    long? CurrentUsed,
    string? Previous,
    long? PreviousUsed,
    long? Until)
{
    /// <summary>
    /// Maps the credential activity to the operator API.
    /// </summary>
    /// <param name="item">
    /// The credential activity to return.
    /// </param>
    public static CredentialActivityResponse From(CredentialActivity item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Current.Value.ToString("N"),
            item.CurrentUsed,
            item.Previous?.Value.ToString("N"),
            item.PreviousUsed,
            item.Until);
    }
}
