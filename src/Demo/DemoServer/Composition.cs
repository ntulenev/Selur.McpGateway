using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Selur.McpGateway.DemoServer;

namespace Selur.McpGateway.Hosting;

/// <summary>
/// Hosts an authenticated, loopback-only MCP server for the standalone demo.
/// </summary>
public static class Composition
{
    /// <summary>
    /// Serves a synthetic project fact using the common read contract.
    /// </summary>
    /// <param name="description">
    /// The purpose of this server's read tool.
    /// </param>
    /// <param name="answer">
    /// The fact returned for CORE.
    /// </param>
    public static async Task RunAsync(string description, string answer)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddOptions<ServerOptions>()
            .BindConfiguration(ServerOptions.SECTION)
            .Validate(options => !string.IsNullOrWhiteSpace(options.Key),
                "Set DemoService__Key.")
            .ValidateOnStart();

        var reader = new ProjectReader(description, answer);
        builder.Services.AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true)
            .WithListToolsHandler(reader.ListAsync).WithCallToolHandler(reader.ReadAsync);
        await using var app = builder.Build();
        var key = app.Services.GetRequiredService<IOptions<ServerOptions>>().Value.Key;
        var requests = 0;
        app.Use(async (context, next) =>
        {
            if (context.Request.Headers.Authorization != $"Bearer {key}")
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            if (context.Request.Path.StartsWithSegments("/mcp"))
                Interlocked.Increment(ref requests);
            await next();
        });
        app.MapGet("/stats",
            () => new { Requests = Volatile.Read(ref requests), reader.Calls });
        app.MapMcp("/mcp");
        await app.RunAsync();
    }
}
