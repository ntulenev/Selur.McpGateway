namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Returns a freshly issued credential exactly once.
/// </summary>
/// <param name="Token">
/// The agent bearer token.
/// </param>
public sealed record TokenResponse(
    string Token)
{
    /// <inheritdoc/>
    public override string ToString() => nameof(TokenResponse);
}
