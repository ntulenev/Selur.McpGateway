using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a template preview.
/// </summary>
/// <param name="Members">
/// All existing local memberships.
/// </param>
/// <param name="Comparison">
/// The tested comparison, absent when there are no edits.
/// </param>
public sealed record TemplatePreviewResponse(
    string[] Members,
    PolicyPreviewResponse? Comparison)
{
    /// <summary>
    /// Maps the template preview to the operator API.
    /// </summary>
    /// <param name="item">
    /// The template preview to return.
    /// </param>
    public static TemplatePreviewResponse From(TemplatePreview item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            [.. item.Members],
            item.Comparison == null ? null : PolicyPreviewResponse.From(item.Comparison));
    }
}
