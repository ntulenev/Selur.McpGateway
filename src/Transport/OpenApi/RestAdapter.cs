using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

using Microsoft.Extensions.Options;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Mcp;

namespace Selur.McpGateway.Transport.OpenApi;

/// <summary>
/// Executes an explicitly scoped request through the bounded downstream client.
/// </summary>
public sealed class RestAdapter
{
    /// <summary>
    /// Uses the same timeout and result limits as MCP exchanges.
    /// </summary>
    /// <param name="clients">
    /// The isolated HTTP client factory.
    /// </param>
    /// <param name="codec">
    /// The response projection policy.
    /// </param>
    /// <param name="options">
    /// The validated downstream timeout.
    /// </param>
    public RestAdapter(
        IHttpClientFactory clients,
        IToolCodec codec,
        IOptions<McpOptions> options)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        _codec = codec ?? throw new ArgumentNullException(nameof(codec));
        ArgumentNullException.ThrowIfNull(options);
        _timeout = options.Value.Timeout;
    }

    /// <summary>
    /// Returns only selected scalar fields for the authorized project.
    /// </summary>
    /// <param name="endpoint">
    /// The registered destination.
    /// </param>
    /// <param name="key">
    /// The protected destination credential.
    /// </param>
    /// <param name="binding">
    /// The reviewed operation.
    /// </param>
    /// <param name="arguments">
    /// The authorized scalar arguments.
    /// </param>
    /// <param name="cancellationToken">
    /// Signals caller cancellation.
    /// </param>
    /// <param name="correlation">
    /// The durable operation reference.
    /// </param>
    public async Task<ToolReply> InvokeAsync(
        ServiceEndpoint endpoint,
        ServiceKey key,
        RestBinding binding,
        ImmutableArray<Argument> arguments,
        string correlation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(key);
        var project = new ProjectId(arguments.Single(a =>
            a.Name == ToolDefinition.ProjectParameter).Value);
        var path = binding.Route.Replace("{" + binding.Parameter + "}",
            Uri.EscapeDataString(project.Value));
        using var request = new HttpRequestMessage(binding.Writes ? HttpMethod.Post :
            HttpMethod.Get, new Uri(endpoint.Address, path));
        if (binding.Writes)
        {
            var status = arguments.Single(a => a.Name.Value == "status").Value;
            request.Headers.Add("Idempotency-Key", correlation);
            request.Content = System.Net.Http.Json.JsonContent.Create(new { status });
        }
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", key.Value);
        using var deadline = CancellationTokenSource
            .CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        try
        {
            using var client = _clients.CreateClient(ToolServer.CLIENT);
            using var response = await client.SendAsync(request,
                deadline.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                if (binding.Writes && response.IsSuccessStatusCode)
                {
                    return new("Outcome unknown. Reconcile this write before retrying.",
                        true)
                    {
                        Uncertain = true
                    };
                }
                return new("Tool execution failed.", true);
            }
            using var json = JsonDocument.Parse(await response.Content
                .ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false),
                new JsonDocumentOptions { AllowDuplicateProperties = false });
            var data = json.RootElement;
            if (data.ValueKind != JsonValueKind.Object ||
                data.TryGetProperty("project", out var returned)
                && (returned.ValueKind != JsonValueKind.String ||
                    returned.GetString() != project.Value))
            {
                return Withheld();
            }
            return _codec.Reply(new() { StructuredContent = data, Content = [] }, key,
                [.. binding.Fields.Select(f => new ParameterName(f))]);
        }
        catch (JsonException)
        {
            return Withheld();
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            throw new ServiceException();
        }
    }

    /// <summary>
    /// Reads a controlled effect label from the independent operation endpoint.
    /// </summary>
    /// <param name="endpoint">
    /// The registered origin.
    /// </param>
    /// <param name="key">
    /// The active destination credential.
    /// </param>
    /// <param name="correlation">
    /// The previously committed operation reference.
    /// </param>
    /// <param name="token">
    /// Signals cancellation.
    /// </param>
    internal async Task<string> LookupAsync(
        ServiceEndpoint endpoint,
        ServiceKey key,
        string correlation,
        CancellationToken token)
    {
        if (!Guid.TryParseExact(correlation, "N", out _))
        {
            throw new ArgumentException("Invalid reference.");
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(_timeout);
        using var client = _clients.CreateClient(ToolServer.CLIENT);
        var path = RestBinding.OutcomePath.Replace("{reference}", correlation);
        using var request = new HttpRequestMessage(HttpMethod.Get,
            new Uri(endpoint.Address, path));
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", key.Value);
        try
        {
            using var response = await client.SendAsync(request,
                deadline.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return "Still unknown";
            }
            using var json = JsonDocument.Parse(await response.Content
                .ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false),
                new JsonDocumentOptions { AllowDuplicateProperties = false });
            var value = json.RootElement;
            if (value.GetProperty("reference").GetString() == correlation &&
                value.GetProperty("outcome")
                    .GetString() is "Applied" or "Not applied" or "Still unknown")
            {
                return value.GetProperty("outcome").GetString()!;
            }
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            return "Still unknown";
        }
        return "Still unknown";
    }

    private static ToolReply Withheld() =>
        new("Service response withheld.", true) { Withheld = true };

    private readonly IHttpClientFactory _clients;
    private readonly IToolCodec _codec;
    private readonly TimeSpan _timeout;
}
