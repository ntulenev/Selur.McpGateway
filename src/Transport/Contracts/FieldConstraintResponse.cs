namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Describes which exact strings the grant editor can offer.
/// </summary>
/// <param name="Name">
/// The argument name.
/// </param>
/// <param name="Type">
/// The scalar JSON type.
/// </param>
/// <param name="Choices">
/// Allowed string literals, or null when no enumeration is declared.
/// </param>
/// <param name="MinimumLength">
/// The minimum number of Unicode scalar values.
/// </param>
/// <param name="MaximumLength">
/// The maximum number of Unicode scalar values.
/// </param>
public sealed record FieldConstraintResponse(
    string Name,
    string Type,
    string[]? Choices,
    int? MinimumLength,
    int? MaximumLength);
