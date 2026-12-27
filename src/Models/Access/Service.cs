namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Registers an immutable destination for a source.
/// </summary>
/// <param name="Id">
/// The unique source prefix.
/// </param>
/// <param name="Endpoint">
/// The approved connection target.
/// </param>
public sealed record Service(
    SourceId Id,
    ServiceEndpoint Endpoint);
