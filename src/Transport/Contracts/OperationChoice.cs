namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Describes one supported or excluded OpenAPI operation.
/// </summary>
/// <param name="Name">
/// The local operation identifier.
/// </param>
/// <param name="Route">
/// The fixed template.
/// </param>
/// <param name="Parameter">
/// The required project parameter.
/// </param>
/// <param name="Fields">
/// Selectable scalar output fields.
/// </param>
/// <param name="Schema">
/// The derived tool input schema.
/// </param>
/// <param name="Reason">
/// The reason an operation cannot be selected.
/// </param>
public sealed record OperationChoice(
    string Name,
    string Route,
    string Parameter,
    string[] Fields,
    string Schema,
    string? Reason)
{

    /// <summary>
    /// Gets the destination idempotency window, zero for a read.
    /// </summary>
    public int RetentionHours { get; init; }
}
