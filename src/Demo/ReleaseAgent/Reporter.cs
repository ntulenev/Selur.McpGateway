using System.Net.Http.Headers;

using Microsoft.Extensions.Options;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Selur.McpGateway.ReleaseAgent;

/// <summary>
/// Connects only to Selur and limits dispatch to the two expected reads.
/// </summary>
/// <param name="options">
/// The temporary gateway endpoint and agent credential.
/// </param>
/// <param name="model">
/// The release reporting model.
/// </param>
internal sealed class Reporter(IOptions<AgentOptions> options, IReleaseModel model)
{
    /// <summary>
    /// Discovers the scoped catalog and runs one bounded release check.
    /// </summary>
    /// <param name="cancellationToken">
    /// The overall deadline.
    /// </param>
    internal async Task<string> RunAsync(CancellationToken cancellationToken)
    {
        using var http = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", options.Value.Token);
        await using var transport = new HttpClientTransport(new()
        {
            Endpoint = options.Value.Endpoint!,
            TransportMode = HttpTransportMode.StreamableHttp,
            EnableStandaloneGetStream = false,
            MaxReconnectionAttempts = 0
        }, http);
        await using var client = await McpClient.CreateAsync(transport,
            cancellationToken: cancellationToken);
        var catalog = await client.ListToolsAsync(cancellationToken: cancellationToken);
        var tools = catalog.Select(entry => entry.ProtocolTool).ToArray();
        if (!tools.Select(t => t.Name).Order(StringComparer.Ordinal)
            .SequenceEqual(_expected))
            throw new InvalidDataException("Unexpected gateway catalog.");

        var pending = _expected.ToHashSet(StringComparer.Ordinal);
        async Task<string> ReadAsync(string name)
        {
            if (!pending.Remove(name))
                throw new InvalidDataException("Unexpected or duplicate tool call.");

            var result = await client.CallToolAsync(name,
                new Dictionary<string, object?> { ["project"] = PROJECT },
                cancellationToken: cancellationToken);
            if (result.IsError == true || result.Content is not [TextContentBlock text])
                throw new InvalidDataException("Gateway read failed.");

            Console.WriteLine($"Selur / {name} / {PROJECT} -> {text.Text}");
            return text.Text;
        }

        var report = await model.ReportAsync(tools, ReadAsync, cancellationToken);
        if (pending.Count != 0 || string.IsNullOrWhiteSpace(report))
            throw new InvalidDataException("Incomplete report.");
        return report;
    }

    /// <summary>
    /// Identifies the only project this demonstration may query.
    /// </summary>
    internal const string PROJECT = "CORE";
    private static readonly string[] _expected = ["issues__read", "releases__read"];
}
