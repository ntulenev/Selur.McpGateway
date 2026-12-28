namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class StubHttpHandler : HttpMessageHandler
{
    internal StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    {
        _send = send;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken) =>
        _send(request, cancellationToken);

    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
}
