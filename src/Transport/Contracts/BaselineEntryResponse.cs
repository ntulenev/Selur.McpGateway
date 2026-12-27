using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a baseline entry.
/// </summary>
/// <param name="Point">
/// The exact published permission and source mapping.
/// </param>
/// <param name="Contract">
/// The tool contract at the pinned revision.
/// </param>
public sealed record BaselineEntryResponse(
    PolicyPointResponse Point,
    TemplateGrantResponse Contract)
{
    /// <summary>
    /// Maps the baseline entry to the operator API.
    /// </summary>
    /// <param name="item">
    /// The baseline entry to return.
    /// </param>
    public static BaselineEntryResponse From(BaselineEntry item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            PolicyPointResponse.From(item.Point),
            TemplateGrantResponse.From(item.Contract));
    }
}
