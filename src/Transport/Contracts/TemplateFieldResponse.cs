using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a template field.
/// </summary>
/// <param name="Name">
/// The input field.
/// </param>
/// <param name="Values">
/// Allowed strings, or an empty array for all valid values.
/// </param>
public sealed record TemplateFieldResponse(
    string Name,
    string[] Values)
{
    /// <summary>
    /// Maps the template field to the operator API.
    /// </summary>
    /// <param name="item">
    /// The template field to return.
    /// </param>
    public static TemplateFieldResponse From(TemplateField item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Name,
            [.. item.Values]);
    }
}
