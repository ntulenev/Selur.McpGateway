using System.Collections.Immutable;
using System.Net.Http.Headers;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ModelContextProtocol.Client;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Mcp;

/// <summary>
/// Opens isolated MCP sessions over pooled HTTP connections.
/// </summary>
public sealed class ToolServer : IToolServer
{
    /// <summary>
    /// Creates an SDK adapter with bounded operation time.
    /// </summary>
    /// <param name="clients">
    /// The HTTP connection factory.
    /// </param>
    /// <param name="codec">
    /// The wire data mapper.
    /// </param>
    /// <param name="options">
    /// Downstream deadlines.
    /// </param>
    /// <param name="logger">
    /// Records failure categories without request or response content.
    /// </param>
    public ToolServer(IHttpClientFactory clients, IToolCodec codec, IOptions<McpOptions> options,
        ILogger<ToolServer> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(clients);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(options);
        _clients = clients;
        _codec = codec;
        _timeout = options.Value.Timeout;
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task<ImmutableArray<ToolDefinition>> DiscoverAsync(Service service, ServiceKey key,
        CancellationToken cancellationToken) => ExchangeAsync(service, key, async (client, token) =>
    {
        var tools = await client.ListToolsAsync(cancellationToken: token).ConfigureAwait(false);
        var catalog = tools.Select(t => _codec.Decode(service.Id, t.ProtocolTool, key)).ToImmutableArray();
        if (catalog.Select(t => t.Id).Distinct().Count() != catalog.Length)
        {
            throw new ServiceException();
        }

        return catalog;
    }, cancellationToken);

    /// <inheritdoc/>
    public Task<ToolReply> InvokeAsync(Service service, ServiceKey key, ToolDefinition tool,
        ImmutableArray<Argument> arguments, CancellationToken cancellationToken) =>
        ExchangeAsync(service, key, async (client, token) =>
        {
            var result = await client.CallToolAsync(_codec.Request(tool.Id.Name, arguments), token).ConfigureAwait(false);
            return _codec.Reply(result, key, tool.Projection);
        }, cancellationToken);

    private async Task<T> ExchangeAsync<T>(Service service, ServiceKey key,
        Func<McpClient, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(key);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        try
        {
            using var http = _clients.CreateClient(CLIENT);
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key.Value);
            await using var transport = new HttpClientTransport(new()
            {
                Endpoint = service.Endpoint.Address,
                TransportMode = HttpTransportMode.StreamableHttp,
                EnableStandaloneGetStream = false,
                MaxReconnectionAttempts = 0
            }, http);
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: deadline.Token)
                .ConfigureAwait(false);
            return await action(client, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // SDK, HTTP and parsing exceptions can include upstream response bodies.
            _logger.LogWarning("MCP exchange failed for source {Source}. Deadline expired: {Expired}",
                service.Id.Value, deadline.IsCancellationRequested);
            throw new ServiceException();
        }
    }

    /// <summary>
    /// Names the isolated HTTP client configuration.
    /// </summary>
    public const string CLIENT = "DownstreamMcp";

    private readonly IHttpClientFactory _clients;
    private readonly IToolCodec _codec;
    private readonly TimeSpan _timeout;
    private readonly ILogger<ToolServer> _logger;
}
