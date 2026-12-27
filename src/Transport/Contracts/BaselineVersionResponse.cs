using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a baseline version.
/// </summary>
/// <param name="Name">
/// The baseline name.
/// </param>
/// <param name="Version">
/// The pinned version.
/// </param>
/// <param name="Role">
/// The local role name.
/// </param>
/// <param name="Author">
/// The administrator who pinned this version.
/// </param>
/// <param name="Revision">
/// The source policy revision.
/// </param>
public sealed record BaselineVersionResponse(
    string Name,
    long Version,
    string Role,
    string Author,
    long Revision)
{
    /// <summary>
    /// Maps the baseline version to the operator API.
    /// </summary>
    /// <param name="item">
    /// The baseline version to return.
    /// </param>
    public static BaselineVersionResponse From(BaselineVersion item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Name,
            item.Version,
            item.Role,
            item.Author,
            item.Revision);
    }
}
