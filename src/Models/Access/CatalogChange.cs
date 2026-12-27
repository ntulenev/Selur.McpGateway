namespace Selur.McpGateway.Models.Access;

/// <summary>
/// An addition or removal and the roles affected by rediscovery.
/// </summary>
/// <param name="Tool">
/// The source qualified name.
/// </param>
/// <param name="Change">
/// The catalog difference.
/// </param>
/// <param name="Roles">
/// Roles whose grants would be removed.
/// </param>
public sealed record CatalogChange(
    string Tool,
    string Change,
    string[] Roles);
