namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Represents one primitive argument with its original type.
/// </summary>
/// <param name="Name">
/// The exact field name.
/// </param>
/// <param name="Value">
/// The decoded string or scalar representation.
/// </param>
/// <param name="Kind">
/// The scalar type used to prevent coercion.
/// </param>
public sealed record Argument(
    ParameterName Name,
    string Value,
    TypeCode Kind);
