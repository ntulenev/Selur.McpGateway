using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// HTTP representation of a parameter name.
/// </summary>
/// <param name="Value">
/// The validated identifier.
/// </param>
public sealed record ParameterNameResponse(
    string Value)
{
    /// <summary>
    /// Maps the parameter name to the operator API.
    /// </summary>
    /// <param name="item">
    /// The parameter name to return.
    /// </param>
    public static ParameterNameResponse From(ParameterName item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(
            item.Value);
    }
}
