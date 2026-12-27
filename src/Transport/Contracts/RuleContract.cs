namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Limits the accepted values of a single parameter.
/// </summary>
/// <param name="Name">
/// The declared field.
/// </param>
/// <param name="Values">
/// Allowed text values or an empty list for any scalar.
/// </param>
public sealed record RuleContract(
    string Name,
    string[] Values);
