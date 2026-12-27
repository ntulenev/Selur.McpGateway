using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Selur.McpGateway.ReleaseAgent;

/// <summary>
/// Replays two model decisions in memory and checks the actual tool outputs.
/// </summary>
internal sealed class OfflineResponses : HttpMessageHandler
{
    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = await request.Content!
            .ReadFromJsonAsync<JsonElement>(cancellationToken);
        if (request.Headers.Authorization != null ||
            body.GetProperty("store").GetBoolean())
            throw new InvalidDataException(
                "Offline requests must omit credentials and storage.");

        var results = body.GetProperty("input").EnumerateArray()
            .Where(item => item.TryGetProperty("type", out var type) &&
                type.GetString() == "function_call_output")
            .ToDictionary(item => item.GetProperty("call_id").GetString()!,
                item => item.GetProperty("output").GetString()!);
        if (body.TryGetProperty("tools", out var tools))
        {
            var name = results.Count == 0 ? "issues__read" : "releases__read";
            var tool = tools.EnumerateArray().Single(entry =>
                entry.GetProperty("name").GetString() == name);
            if (!tool.GetProperty("strict").GetBoolean() ||
                tool.GetProperty("parameters")
                    .GetProperty("additionalProperties").GetBoolean())
                throw new InvalidDataException("Expected a strict project read.");
            return Reply(new
            {
                type = "function_call",
                name,
                call_id = "call_" + name,
                arguments = JsonSerializer.Serialize(new { project = Reporter.PROJECT })
            });
        }

        if (!results["call_issues__read"].Contains("CORE-42", StringComparison.Ordinal) ||
            !results["call_releases__read"].Contains("16:00 UTC",
                StringComparison.Ordinal))
            throw new InvalidDataException(
                "Both upstream results must reach the final request.");

        return Reply(new
        {
            type = "message",
            content = new[] { new { type = "output_text",
                text = "Hold the 14 May 16:00 UTC release until CORE-42 is resolved." } }
        });
    }

    private static HttpResponseMessage Reply(object item) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new
        {
            status = "completed",
            output = new[] { item }
        })
    };
}
