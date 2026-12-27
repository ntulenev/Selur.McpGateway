namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Reports the last known comparison even when a later attempt failed.
/// </summary>
/// <param name="Minutes">
/// The polling interval or zero when disabled.
/// </param>
/// <param name="Attempted">
/// The last attempted check in Unix milliseconds.
/// </param>
/// <param name="Succeeded">
/// The last successful check in Unix milliseconds.
/// </param>
/// <param name="Failed">
/// Whether the last attempt failed.
/// </param>
/// <param name="Changes">
/// The last observed differences.
/// </param>
/// <param name="Revision">
/// The local revision used for the last comparison.
/// </param>
public sealed record CatalogStatus(
    int Minutes,
    long? Attempted,
    long? Succeeded,
    bool Failed,
    CatalogChange[] Changes,
    long? Revision);
