using Microsoft.Extensions.Options;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Hosting;

/// <summary>
/// Delivers reference-only events outside the tool dispatch path.
/// </summary>
internal sealed class WebhookWorker : BackgroundService
{
    /// <summary>
    /// Connects a single receiver to its durable queue.
    /// </summary>
    /// <param name="queue">
    /// The notification port.
    /// </param>
    /// <param name="options">
    /// The validated receiver settings.
    /// </param>
    /// <param name="clients">
    /// The dedicated HTTP client factory.
    /// </param>
    /// <param name="clock">
    /// Schedules the next queue poll after idle or failed delivery.
    /// </param>
    /// <param name="logger">
    /// Receives failures without addresses or request content.
    /// </param>
    public WebhookWorker(
        INotificationQueue queue,
        IOptions<NotificationOptions> options,
        IHttpClientFactory clients,
        TimeProvider clock,
        ILogger<WebhookWorker> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(options);
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _endpoint = options.Value.Endpoint;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (_endpoint != null && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_queue.Take() is { } message)
                {
                    await DeliverAsync(message, stoppingToken).ConfigureAwait(false);
                    continue;
                }
            }
            catch (Exception error)
                when (error is HttpRequestException or OperationCanceledException
                or IOException or Microsoft.Data.Sqlite.SqliteException)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                _logger.LogWarning(
                    "Notification delivery interrupted." +
                    " Check receiver and queue availability.");
            }
            await Task.Delay(_pollInterval, _clock, stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task DeliverAsync(
        OperatorNotification message,
        CancellationToken stoppingToken)
    {
        using var client = _clients.CreateClient(CLIENT);
        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = JsonContent.Create(message)
        };
        using var response = await client.SendAsync(request,
            HttpCompletionOption.ResponseHeadersRead,
            stoppingToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            _queue.Complete(message.EventId);
        }
        else
        {
            _logger.LogWarning("Notification receiver returned HTTP {Status}",
                (int)response.StatusCode);
        }
    }

    /// <summary>
    /// Names the client configured for private webhook delivery.
    /// </summary>
    internal const string CLIENT = "OperatorWebhook";
    private static readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(1);
    private readonly INotificationQueue _queue;
    private readonly IHttpClientFactory _clients;
    private readonly TimeProvider _clock;
    private readonly string? _endpoint;
    private readonly ILogger<WebhookWorker> _logger;
}
