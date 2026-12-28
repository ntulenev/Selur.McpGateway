using System.Net;
using System.Net.Http.Json;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Moq;

using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Hosting;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class HostWorkerTests
{
    [Theory]
    [InlineData(HttpStatusCode.Accepted, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    public async Task WebhookAcknowledgesOnlySuccessfulDeliveryAsync(HttpStatusCode status, bool delivered)
    {
        const string endpoint = "https://receiver.example.test/events";
        var message = new OperatorNotification("event-42", "approval", "case-1");
        var queue = new Mock<INotificationQueue>();
        var nextPoll = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = true;
        queue.Setup(q => q.Take()).Returns(() =>
        {
            if (first)
            {
                first = false;
                return message;
            }
            nextPoll.TrySetResult();
            return null;
        });
        var clients = new Mock<IHttpClientFactory>();
        using var handler = new StubHttpHandler(async (request, token) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(new Uri(endpoint), request.RequestUri);
            Assert.Equal(message, await request.Content!.ReadFromJsonAsync<OperatorNotification>(token));
            return new HttpResponseMessage(status);
        });
        clients.Setup(c => c.CreateClient(WebhookWorker.CLIENT)).Returns(() => new HttpClient(handler, false));
        using var loggers = LoggerFactory.Create(_ => { });
        using var worker = new WebhookWorker(queue.Object, Options.Create(new NotificationOptions
        {
            Endpoint = endpoint
        }), clients.Object, new TestClock(), loggers.CreateLogger<WebhookWorker>());

        await RunUntilAsync(worker, nextPoll.Task);
        clients.Verify(c => c.CreateClient(WebhookWorker.CLIENT), Times.Once);
        queue.Verify(q => q.Complete(message.EventId), delivered ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task RetentionUsesTheConfiguredCutoffAgainstTheHostClockAsync()
    {
        var clock = new TestClock();
        var purged = new TaskCompletionSource<DateTimeOffset>(TaskCreationOptions.RunContinuationsAsynchronously);
        var audit = new Mock<IAuditTrail>();
        audit.Setup(a => a.Purge(It.IsAny<DateTimeOffset>())).Returns((DateTimeOffset cutoff) =>
        {
            purged.TrySetResult(cutoff);
            return 3;
        });
        using var loggers = LoggerFactory.Create(_ => { });
        using var worker = new AuditMaintenance(audit.Object, clock,
            Options.Create(new StorageOptions { RetentionDays = 30 }), loggers.CreateLogger<AuditMaintenance>());
        await RunUntilAsync(worker, purged.Task);
        Assert.Equal(clock.Now.AddDays(-30), await purged.Task);
        audit.Verify(a => a.Purge(It.IsAny<DateTimeOffset>()), Times.Once);
    }

    private static async Task RunUntilAsync(Microsoft.Extensions.Hosting.BackgroundService worker, Task signal)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await worker.StartAsync(deadline.Token);
        try
        {
            var completed = await Task.WhenAny(signal, worker.ExecuteTask!).WaitAsync(deadline.Token);
            await completed;
            Assert.Same(signal, completed);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }
}
