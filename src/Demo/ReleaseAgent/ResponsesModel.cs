using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.Extensions.Options;

using ModelContextProtocol.Protocol;

namespace Selur.McpGateway.ReleaseAgent;

/// <summary>
/// Runs a stateless Responses API conversation using the discovered schemas.
/// </summary>
/// <param name="http">
/// The isolated model transport.
/// </param>
/// <param name="options">
/// The model selected for this run.
/// </param>
internal sealed class ResponsesModel(HttpClient http,
    IOptions<AgentOptions> options) : IReleaseModel
{
    /// <inheritdoc/>
    public async Task<string> ReportAsync(
        IReadOnlyCollection<Tool> tools,
        Func<string, Task<string>> read,
        CancellationToken cancellationToken)
    {
        var remaining = tools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
        var input = new List<object> { new { role = "user", content = QUESTION } };
        while (remaining.Count > 0)
        {
            var output = await SendAsync(new
            {
                model = options.Value.Model,
                store = false,
                input,
                tools = remaining.Values.Select(tool => new
                {
                    type = "function",
                    name = tool.Name,
                    description = tool.Description,
                    parameters = tool.InputSchema,
                    strict = true
                }),
                tool_choice = "required",
                parallel_tool_calls = false
            }, cancellationToken);
            var call = output.Single(item =>
                item.GetProperty("type").GetString() == "function_call");
            var name = call.GetProperty("name").GetString()!;
            var id = call.GetProperty("call_id").GetString();
            if (!remaining.Remove(name) ||
                string.IsNullOrEmpty(id) || !IsProjectRead(call))
                throw new InvalidDataException(
                    "Model requested an unexpected operation.");

            foreach (var item in output)
                input.Add(item);
            input.Add(new
            {
                type = "function_call_output",
                call_id = id,
                output = await read(name)
            });
        }

        var answer = await SendAsync(new
        {
            model = options.Value.Model,
            store = false,
            input
        }, cancellationToken);
        var parts = answer.Where(item =>
            item.GetProperty("type").GetString() == "message")
            .SelectMany(item => item.GetProperty("content").EnumerateArray())
            .Where(item => item.GetProperty("type").GetString() == "output_text");
        return string.Join(Environment.NewLine,
            parts.Select(item => item.GetProperty("text").GetString()));
    }

    private static bool IsProjectRead(JsonElement call)
    {
        using var args = JsonDocument.Parse(call.GetProperty("arguments").GetString()!);
        var fields = args.RootElement.EnumerateObject().ToArray();
        return fields is [var field] && field.NameEquals("project") &&
            field.Value.ValueKind == JsonValueKind.String &&
            field.Value.GetString() == Reporter.PROJECT;
    }

    private async Task<JsonElement[]> SendAsync(
        object body,
        CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("responses",
            body, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content
            .ReadFromJsonAsync<JsonElement>(cancellationToken);
        if (result.GetProperty("status").GetString() != "completed")
            throw new InvalidDataException("Incomplete model response.");
        return result.GetProperty("output").EnumerateArray().ToArray();
    }

    private const string QUESTION =
        "Can CORE ship? Read the blockers and release window for CORE once each. " +
        "Use both results. Answer in one sentence with the issue ID," +
        " recommendation and scheduled time in UTC.";
}
