using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of an access report.
/// </summary>
/// <param name="Revision">
/// The reviewed policy revision.
/// </param>
/// <param name="From">
/// The beginning of the reporting period.
/// </param>
/// <param name="Through">
/// The last included instant.
/// </param>
/// <param name="CoverageSince">
/// The earliest reliable time after upgrades and retention.
/// </param>
/// <param name="HasUnattributed">
/// Whether legacy permitted calls lack either policy identifier.
/// </param>
/// <param name="Entries">
/// Each current membership and permission, including inactive bindings.
/// </param>
/// <param name="Complete">
/// Indicates that the requested period has full attribution coverage.
/// </param>
public sealed record AccessReportResponse(
    long Revision,
    DateTimeOffset From,
    DateTimeOffset Through,
    DateTimeOffset CoverageSince,
    bool HasUnattributed,
    ReviewEntryResponse[] Entries,
    bool Complete)
{
    /// <summary>
    /// Maps the access report to the operator API.
    /// </summary>
    /// <param name="item">
    /// The access report to return.
    /// </param>
    public static AccessReportResponse Map(AccessReport item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Revision,
            item.From,
            item.Through,
            item.CoverageSince,
            item.HasUnattributed,
            [.. item.Entries.Select(ReviewEntryResponse.From)],
            item.Complete);
    }
}
