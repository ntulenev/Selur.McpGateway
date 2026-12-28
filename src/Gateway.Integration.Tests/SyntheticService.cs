using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Selur.McpGateway.Gateway.Integration.Tests;

internal sealed class SyntheticService : IAsyncDisposable
{
    internal SyntheticService(string name)
    {
        Name = name;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true)
            .WithListToolsHandler(ListAsync).WithCallToolHandler(CallAsync);
        _app = builder.Build();
        _app.Use(async (context, next) =>
        {
            Interlocked.Increment(ref _requests);
            if (context.Request.Headers.Authorization != $"Bearer {Key}")
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            await next();
        });
        _app.MapMcp("/mcp");
    }

    internal Task StartAsync() => _app.StartAsync();

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private ValueTask<ListToolsResult> ListAsync(RequestContext<ListToolsRequestParams> request,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _discoveries);
        var tools = new List<Tool>
        {
            new()
            {
                Name = "read",
                Description = "Read the current task.",
                InputSchema = ReadSchema ?? JsonSerializer.SerializeToElement(new
                {
                    type = "object",
                    properties = new { project = new { type = "string", description = Revision } },
                    required = new[] { "project" }
                })
            }
        };
        if (Name == "jira")
        {
            tools.Add(new Tool
            {
                Name = "transition",
                Description = "Update the task status.",
                InputSchema = JsonSerializer.SerializeToElement(new
                {
                    type = "object",
                    properties = new { project = new { type = "string" }, status = new { type = "string" } },
                    required = new[] { "project", "status" }
                })
            });
        }

        return ValueTask.FromResult(new ListToolsResult { Tools = tools });
    }

    private async ValueTask<CallToolResult> CallAsync(RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _invocations);
        await Task.Delay(Delay, cancellationToken);
        var input = request.Params!;
        if (input.Name == "transition")
        {
            Status = input.Arguments!["status"].GetString()!;
        }

        var text = EchoSecret ? Key : $"{Name} {input.Arguments!["project"].GetString()} {Status}";
        return new CallToolResult { Content = [new TextContentBlock { Text = text }], IsError = Fail };
    }

    internal JsonElement? ReadSchema { get; set; }
    internal string Revision { get; set; } = "Original";
    internal string Name { get; }
    internal Uri Endpoint => new(_app.Urls.Single() + "/mcp");
    internal int Requests => Volatile.Read(ref _requests);
    internal string Key { get; set; } = Guid.NewGuid().ToString("N");
    internal string Status { get; private set; } = "Open";
    internal bool EchoSecret { get; set; }
    internal bool Fail { get; set; }
    internal TimeSpan Delay { get; set; }

    private readonly WebApplication _app;
    internal int Invocations => Volatile.Read(ref _invocations);
    internal int Discoveries => Volatile.Read(ref _discoveries);
    private int _invocations;
    private int _discoveries;
    private int _requests;
}
