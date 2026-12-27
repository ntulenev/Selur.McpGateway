using System.Net.Http.Headers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Selur.McpGateway.ReleaseAgent;

namespace Selur.McpGateway.Hosting;

/// <summary>
/// Composes the console agent and bounds the lifetime of a single run.
/// </summary>
internal static class Composition
{
    /// <summary>
    /// Runs a release report and returns a nonzero exit code on failure.
    /// </summary>
    internal static async Task<int> RunAsync()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddOptions<AgentOptions>()
            .BindConfiguration(AgentOptions.SECTION)
            .Configure(o =>
                o.ApiKey = o.Live ? builder.Configuration["OPENAI_API_KEY"] ?? "" : "")
            .Validate(o => o.Endpoint is
            {
                IsAbsoluteUri: true, Scheme: "http", Host: "127.0.0.1",
                AbsolutePath: "/mcp", UserInfo: "", Query: "", Fragment: ""
            } && !string.IsNullOrWhiteSpace(o.Token),
                "Supply a local Selur endpoint and an agent token.")
            .Validate(o => !o.Live || !string.IsNullOrWhiteSpace(o.ApiKey) &&
                !string.IsNullOrWhiteSpace(o.Model),
                "Live mode requires OPENAI_API_KEY and a model.").ValidateOnStart();

        builder.Services.AddSingleton(services =>
        {
            var options = services.GetRequiredService<IOptions<AgentOptions>>().Value;
            HttpMessageHandler handler = options.Live
                ? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }
                : new OfflineResponses();
            var http = new HttpClient(handler)
            {
                BaseAddress =
                new Uri("https://api.openai.com/v1/")
            };
            if (options.Live)
                http.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", options.ApiKey);
            return http;
        });
        builder.Services.AddSingleton<IReleaseModel, ResponsesModel>();
        builder.Services.AddSingleton<Reporter>();

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            using var host = builder.Build();
            await host.StartAsync(timeout.Token);
            var reporter = host.Services.GetRequiredService<Reporter>();
            Console.WriteLine(await reporter.RunAsync(timeout.Token));
            await host.StopAsync(timeout.Token);
            return 0;
        }
        catch (HttpRequestException error) when (error.StatusCode.HasValue)
        {
            Console.Error.WriteLine(
                $"HTTP request failed ({(int)error.StatusCode})." +
                " Check credentials and model access.");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(
                $"Release demo failed ({error.GetType().Name})." +
                " Check the local setup and response.");
        }
        return 1;
    }
}
