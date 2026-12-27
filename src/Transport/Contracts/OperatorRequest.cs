namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// The name and permission of an operator.
/// </summary>
/// <param name="Name">
/// The account name.
/// </param>
/// <param name="Permission">
/// The requested role.
/// </param>
public sealed record OperatorRequest(
    string Name,
    string Permission);
