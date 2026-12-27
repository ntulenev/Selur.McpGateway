namespace Selur.McpGateway.Models.Audit;

/// <summary>
/// Contains the entire payload that may leave the gateway.
/// </summary>
/// <param name="EventId">
/// The stable delivery identifier.
/// </param>
/// <param name="Type">
/// The event category.
/// </param>
/// <param name="Reference">
/// The review or dispatch reference.
/// </param>
public sealed record OperatorNotification(
    string EventId,
    string Type,
    string Reference);
