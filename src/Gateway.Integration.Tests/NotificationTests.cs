using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class NotificationTests : ICurrentOperator
{
    public string Name => "fixture";

    [Fact]
    public async Task ResendsOnlyTheSameReferenceAfterRestartAndRechecksAccessAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        await using var receiver = builder.Build();
        var events = Channel.CreateUnbounded<JsonElement>();
        var attempts = 0;
        var path = "/" + Guid.NewGuid().ToString("N");
        receiver.MapPost(path, async context =>
        {
            var data = await context.Request.ReadFromJsonAsync<JsonElement>();
            if (context.Request.Headers.Authorization.Count != 0)
            {
                context.Response.StatusCode = 403;
                return;
            }
            await events.Writer.WriteAsync(data);
            if (Interlocked.Increment(ref attempts) == 1)
            {
                context.Abort();
                return;
            }
            context.Response.StatusCode = 204;
        });
        await receiver.StartAsync();
        var clock = new TestClock();
        await using var jira = new SyntheticService("jira");
        await jira.StartAsync();
        await using var host = new GatewayHost { Clock = clock, Webhook = new(receiver.Urls.Single() + path) };
        await host.StartAsync();
        var token = await host.RegisterAsync(jira);
        host.Admin.Allow(new("reporting"), new(new("jira"), new("transition")), [new(new("status"), ["Done"])]);
        host.Admin.Review(new(new("jira"), new("transition")), true);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        JsonElement first;
        await using (var client = await GatewayTests.ClientAsync(host.Endpoint, token))
        {
            var response = await client.CallToolAsync("jira__transition",
                new Dictionary<string, object?> { ["project"] = "CORE", ["status"] = "Done" });
            Assert.True(response.IsError);
            first = await events.Reader.ReadAsync(limit.Token);
            Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
        }
        var approval = Assert.Single(host.Reviews.Waiting(false));
        Assert.Equal(["eventId", "reference", "type"], first.EnumerateObject().Select(p => p.Name).Order());
        Assert.True(Guid.TryParseExact(first.GetProperty("eventId").GetString(), "N", out _));
        Assert.Equal("review.pending", first.GetProperty("type").GetString());
        Assert.Equal(approval.Id.Value.ToString("N"), first.GetProperty("reference").GetString());
        using (var monitor = host.Client(host.OperatorToken))
        {
            Assert.Equal(new DeliveryStatus(true, 1, 1, 0),
                await monitor.GetFromJsonAsync<DeliveryStatus>("/api/deliveries", limit.Token));
        }
        await host.RestartAsync();
        clock.Now = clock.Now.AddSeconds(3);
        var retry = await events.Reader.ReadAsync(limit.Token);
        Assert.Equal(first.GetRawText(), retry.GetRawText());
        clock.Now = approval.Expires.AddMinutes(-1);
        var reminder = await events.Reader.ReadAsync(limit.Token);
        Assert.Equal("review.expiring", reminder.GetProperty("type").GetString());
        Assert.Equal(approval.Id.Value.ToString("N"), reminder.GetProperty("reference").GetString());
        Assert.NotEqual(first.GetProperty("eventId").GetString(), reminder.GetProperty("eventId").GetString());
        host.Admin.Assign(new(new("reports"), new("reporting"), new("CORE")), false);
        using var admin = host.Client(host.OperatorToken);
        var decision = new { approve = true, reason = "Verified" };
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsJsonAsync("/api/approvals/" + approval.Id.Value.ToString("N"), decision, limit.Token)).StatusCode);
        Assert.DoesNotContain(path, host.Logs.Entries);
        host.AssertNotPersisted(path);
    }

    [Fact]
    public void BoundsAttemptsAndSeparatesReceiversAcrossRecovery()
    {
        var file = Path.GetTempFileName();
        try
        {
            var storage = Options.Create(new StorageOptions { Path = file });
            var first = Options.Create(new NotificationOptions { Endpoint = "https://one.example.test" });
            var second = Options.Create(new NotificationOptions { Endpoint = "https://two.example.test" });
            var clock = new TestClock();
            var database = new Database(storage, first);
            var trail = new AuditTrail(database, clock, this);
            var entry = new CallRecord(clock.Now, new("reports"), new(new("jira"), new("read")), true,
                "Pending", TimeSpan.Zero);
            trail.Append(entry);
            var queue = new NotificationQueue(new Database(storage, first), clock, first);
            var message = Assert.IsType<OperatorNotification>(queue.Take());
            Assert.Equal("call.unresolved", message.Type);
            Assert.Equal(entry.Correlation, message.Reference);
            for (var attempt = 1; attempt < 5; attempt++)
            {
                Assert.Null(queue.Take());
                clock.Now = clock.Now.AddMinutes(1);
                var other = new NotificationQueue(new Database(storage, second), clock, second);
                Assert.Null(other.Take());
                queue = new NotificationQueue(new Database(storage, first), clock, first);
                Assert.Equal(message, queue.Take());
            }
            clock.Now = clock.Now.AddDays(1);
            Assert.Null(queue.Take());
            Assert.Equal(new DeliveryStatus(true, 0, 0, 1), queue.Status());
            trail.RecordFinding(entry.Correlation, new("Not applied"), new("OPS-8"));
            Assert.Equal(0, queue.Status().Exhausted);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(file);
        }
    }

    [Fact]
    public async Task RequiresOptInAndRejectsRemoteCleartextAsync()
    {
        await using var host = new GatewayHost();
        await host.StartAsync();
        Assert.False(host.Resolve<IDeliveryMonitor>().Status().Enabled);
        Assert.Null(host.Resolve<INotificationQueue>().Take());
        await using var invalid = new GatewayHost { Webhook = new("http://receiver.example.test") };
        await Assert.ThrowsAsync<OptionsValidationException>(() => invalid.StartAsync());
    }
}
