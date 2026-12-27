using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Reports a named budget or capacity and its current use.
/// </summary>
/// <param name="Name">
/// The affected account or service.
/// </param>
/// <param name="Limit">
/// Zero for unlimited, otherwise a ceiling.
/// </param>
/// <param name="Used">
/// Current usage.
/// </param>
public sealed record UsageResponse(
    string Name,
    int Limit,
    int Used)
{
    /// <summary>
    /// Maps the usage to the operator API.
    /// </summary>
    /// <param name="item">
    /// The usage to return.
    /// </param>
    public static UsageResponse From(Usage item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Name,
            item.Limit,
            item.Used);
    }
}
