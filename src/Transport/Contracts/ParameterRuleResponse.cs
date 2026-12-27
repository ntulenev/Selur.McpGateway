using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a parameter rule.
/// </summary>
/// <param name="Name">
/// The permitted field.
/// </param>
/// <param name="Values">
/// Exact strings, or an empty list for any scalar.
/// </param>
public sealed record ParameterRuleResponse(
    ParameterNameResponse Name,
    string[] Values)
{
    /// <summary>
    /// Maps the parameter rule to the operator API.
    /// </summary>
    /// <param name="item">
    /// The parameter rule to return.
    /// </param>
    public static ParameterRuleResponse From(ParameterRule item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            ParameterNameResponse.From(item.Name),
            [.. item.Values]);
    }
}
