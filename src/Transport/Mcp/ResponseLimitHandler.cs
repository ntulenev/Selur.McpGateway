namespace Selur.McpGateway.Transport.Mcp;

/// <summary>
/// Bounds downstream HTTP bodies before SDK deserialization.
/// </summary>
public sealed class ResponseLimitHandler : DelegatingHandler
{
    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request,
            cancellationToken).ConfigureAwait(false);
        try
        {
            await response.Content.LoadIntoBufferAsync(MAX_BODY_BYTES,
                cancellationToken).ConfigureAwait(false);
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private const int MAX_BODY_BYTES = 4 * 1024 * 1024;
}
