using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a role baseline.
/// </summary>
/// <param name="Name">
/// The local baseline identifier.
/// </param>
/// <param name="Version">
/// The immutable baseline version.
/// </param>
/// <param name="Role">
/// The role under comparison.
/// </param>
/// <param name="Revision">
/// The pinned live revision.
/// </param>
/// <param name="Author">
/// The administrator who pinned the baseline.
/// </param>
/// <param name="At">
/// The pin time.
/// </param>
/// <param name="Entries">
/// All published grants of the role.
/// </param>
public sealed record RoleBaselineResponse(
    string Name,
    long Version,
    RoleIdResponse Role,
    long Revision,
    string Author,
    DateTimeOffset At,
    BaselineEntryResponse[] Entries)
{
    /// <summary>
    /// Maps the role baseline to the operator API.
    /// </summary>
    /// <param name="item">
    /// The role baseline to return.
    /// </param>
    public static RoleBaselineResponse From(RoleBaseline item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Name,
            item.Version,
            RoleIdResponse.From(item.Role),
            item.Revision,
            item.Author,
            item.At,
            [.. item.Entries.Select(BaselineEntryResponse.From)]);
    }
}
