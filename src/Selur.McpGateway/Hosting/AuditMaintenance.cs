using Microsoft.Extensions.Options;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Hosting;

/// <summary>
/// Runs retention at startup and once a day when explicitly enabled.
/// </summary>
internal sealed class AuditMaintenance : BackgroundService
{
    /// <summary>
    /// Connects the maintenance job to its dependencies.
    /// </summary>
    /// <param name="audit">
    /// The audit store.
    /// </param>
    /// <param name="clock">
    /// The UTC clock.
    /// </param>
    /// <param name="options">
    /// The retention settings.
    /// </param>
    /// <param name="logger">
    /// Receives maintenance status only.
    /// </param>
    public AuditMaintenance(
        IAuditTrail audit,
        TimeProvider clock,
        IOptions<StorageOptions> options,
        ILogger<AuditMaintenance> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(options);
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _days = options.Value.RetentionDays;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (_days > 0 && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                var removed = _audit.Purge(_clock.GetUtcNow().AddDays(-_days));
                _logger.LogInformation("Removed {Count} completed calls", removed);
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                _logger.LogError(
                    "Audit maintenance failed. Check database access and disk space.");
            }
            await Task.Delay(TimeSpan.FromDays(1),
                _clock, stoppingToken).ConfigureAwait(false);
        }
    }

    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly int _days;
    private readonly ILogger<AuditMaintenance> _logger;
}
