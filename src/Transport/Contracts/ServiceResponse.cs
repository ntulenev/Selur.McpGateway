namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Describes a registered service without its credentials.
/// </summary>
/// <param name="Source">
/// The catalog prefix.
/// </param>
/// <param name="Endpoint">
/// The registered URL.
/// </param>
public sealed record ServiceResponse(
    string Source,
    string Endpoint);
