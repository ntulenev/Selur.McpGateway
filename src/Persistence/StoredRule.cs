namespace Selur.McpGateway.Persistence;

/// <summary>
/// Stores an argument policy without persisting domain object structure.
/// </summary>
/// <param name="Name">
/// The field name.
/// </param>
/// <param name="Values">
/// The exact permitted strings.
/// </param>
internal sealed record StoredRule(
    string Name,
    string[] Values);
