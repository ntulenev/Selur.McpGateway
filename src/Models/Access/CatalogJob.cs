namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Reserves discovery against a specific registry and schedule.
/// </summary>
/// <param name="Source">
/// The scheduled MCP source.
/// </param>
/// <param name="Revision">
/// The local policy revision.
/// </param>
/// <param name="Ticket">
/// The unique scan reference.
/// </param>
public sealed record CatalogJob(
    SourceId Source,
    long Revision,
    string Ticket);
