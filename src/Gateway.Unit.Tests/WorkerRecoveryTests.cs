using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Moq;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Hosting;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class WorkerRecoveryTests
{
    [Fact]
    public async Task CatalogResumesAfterAStorageErrorAndSpacesSuccessfulComparisonsAsync()
    {
        var clock = new WorkerClock();
        var catalog = new Mock<ICatalogAdministration>();
        var exhausted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        catalog.SetupSequence(c => c.CheckNextAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SqliteException("busy", 5))
            .ReturnsAsync(true)
            .Returns(() =>
            {
                exhausted.TrySetResult();
                return Task.FromResult(false);
            });
        using var loggers = LoggerFactory.Create(_ => { });
        using var worker = new CatalogWorker(catalog.Object, clock, loggers.CreateLogger<CatalogWorker>());
        await RunAsync(worker, async token =>
        {
            await clock.TickAsync(TimeSpan.FromSeconds(30), token);
            await clock.TickAsync(TimeSpan.FromSeconds(30), token);
            await clock.TickAsync(TimeSpan.FromSeconds(1), token);
            await exhausted.Task.WaitAsync(token);
        });
        catalog.Verify(c => c.CheckNextAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task FailedRetentionWaitsADayBeforeTryingAgainAsync()
    {
        var clock = new WorkerClock();
        var audit = new Mock<IAuditTrail>();
        var purged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cutoff = clock.GetUtcNow().AddDays(-7);
        audit.SetupSequence(a => a.Purge(cutoff)).Throws(new SqliteException("busy", 5))
            .Returns(() =>
            {
                purged.TrySetResult();
                return 1;
            });
        using var loggers = LoggerFactory.Create(_ => { });
        using var worker = new AuditMaintenance(audit.Object, clock,
            Options.Create(new StorageOptions { RetentionDays = 7 }), loggers.CreateLogger<AuditMaintenance>());
        await RunAsync(worker, async token =>
        {
            await clock.TickAsync(TimeSpan.FromDays(1), token);
            await purged.Task.WaitAsync(token);
        });
        audit.Verify(a => a.Purge(cutoff), Times.Exactly(2));
    }

    [Fact]
    public async Task InterruptedDeliveryWaitsBeforePollingAndShutdownDoesNotAcknowledgeAsync()
    {
        var clock = new WorkerClock();
        var queue = new Mock<INotificationQueue>();
        queue.Setup(q => q.Take()).Returns(new OperatorNotification("event", "call.unresolved", "trace"));
        var clients = new Mock<IHttpClientFactory>();
        var inFlight = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        using var handler = new StubHttpHandler(async (_, token) =>
        {
            if (++attempts == 1)
                throw new HttpRequestException("offline");
            inFlight.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("Request completed without cancellation.");
        });
        clients.Setup(c => c.CreateClient(WebhookWorker.CLIENT)).Returns(() => new HttpClient(handler, false));
        using var loggers = LoggerFactory.Create(_ => { });
        using var worker = new WebhookWorker(queue.Object, Options.Create(new NotificationOptions
        {
            Endpoint = "https://receiver.example.test/events"
        }), clients.Object, clock, loggers.CreateLogger<WebhookWorker>());
        await RunAsync(worker, async token =>
        {
            await clock.TickAsync(TimeSpan.FromSeconds(1), token);
            await inFlight.Task.WaitAsync(token);
        });
        Assert.Equal(2, attempts);
        queue.Verify(q => q.Complete(It.IsAny<string>()), Times.Never);
    }

    private static async Task RunAsync(BackgroundService worker, Func<CancellationToken, Task> exercise)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await worker.StartAsync(deadline.Token);
        try
        {
            await exercise(deadline.Token);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
        if (worker.ExecuteTask!.IsFaulted)
            await worker.ExecuteTask;
    }
}
