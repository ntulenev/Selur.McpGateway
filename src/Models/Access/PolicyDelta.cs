namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Links two retained values of one policy target.
/// </summary>
/// <param name="Before">
/// The value before the transaction.
/// </param>
/// <param name="After">
/// The value committed with the revision.
/// </param>
public sealed record PolicyDelta(
    PolicyPoint Before,
    PolicyPoint After);
