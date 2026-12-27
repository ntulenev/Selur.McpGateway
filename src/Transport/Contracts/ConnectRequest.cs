namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Connects a downstream service.
/// </summary>
/// <param name="Source">
/// The service prefix.
/// </param>
/// <param name="Endpoint">
/// The Streamable HTTP URL.
/// </param>
/// <param name="Key">
/// The service bearer credential.
/// </param>
public sealed record ConnectRequest(
    string Source,
    string Endpoint,
    string Key)
{
    /// <inheritdoc/>
    public override string ToString() => nameof(ConnectRequest);
}
