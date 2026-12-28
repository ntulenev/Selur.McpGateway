using Selur.McpGateway.Abstractions.Application;

namespace Selur.McpGateway.Hosting;

/// <summary>
/// Runs a single bounded discovery at a time for opted-in sources.
/// </summary>
internal sealed class CatalogWorker : BackgroundService
{
    /// <summary>
    /// Connects the maintenance worker to the comparison use case.
    /// </summary>
    /// <param name="admin">
    /// The application service.
    /// </param>
    /// <param name="clock">
    /// Schedules polling and the pause between comparisons.
    /// </param>
    /// <param name="logger">
    /// Receives sanitized maintenance failures.
    /// </param>
    public CatalogWorker(
        ICatalogAdministration admin,
        TimeProvider clock,
        ILogger<CatalogWorker> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _admin = admin ?? throw new ArgumentNullException(nameof(admin));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(_interval, _clock, stoppingToken).ConfigureAwait(false);
            try
            {
                while (!stoppingToken.IsCancellationRequested &&
                    await _admin.CheckNextAsync(stoppingToken).ConfigureAwait(false))
                {
                    await Task.Delay(_spacing, _clock, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                _logger.LogWarning(
                    "Catalog monitoring paused. Check database availability.");
            }
        }
    }

    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _spacing = TimeSpan.FromSeconds(1);
    private readonly ICatalogAdministration _admin;
    private readonly TimeProvider _clock;
    private readonly ILogger<CatalogWorker> _logger;
}
