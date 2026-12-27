namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Requests catalog discovery with an optional credential rotation.
/// </summary>
/// <param name="Source">
/// The registered service.
/// </param>
/// <param name="Key">
/// The optional replacement key.
/// </param>
public sealed record RefreshRequest(
    string Source,
    string? Key)
{
    /// <inheritdoc/>
    public override string ToString() => nameof(RefreshRequest);
}
