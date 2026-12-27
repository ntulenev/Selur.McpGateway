using System.Text.Json;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Represents a single synthetic call and its expected access decision.
/// </summary>
/// <param name="Agent">
/// The example agent.
/// </param>
/// <param name="Tool">
/// The qualified tool.
/// </param>
/// <param name="Arguments">
/// The proposed flat JSON object.
/// </param>
/// <param name="Expected">
/// The expected decision.
/// </param>
public sealed record CaseRequest(
    string Agent,
    string Tool,
    JsonElement Arguments,
    string Expected)
{
    /// <summary>
    /// Converts scalar input through the live transport codec.
    /// </summary>
    public PolicyCase ToCase()
    {
        const int parts = 2;
        ArgumentNullException.ThrowIfNull(Tool);
        var names = Tool.Split("__", parts, StringSplitOptions.None);
        if (names.Length != parts || Arguments.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Check the qualified tool and arguments.");
        }
        var values = Mcp.ToolCodec.ParseFields(Arguments.EnumerateObject()
            .Select(p => KeyValuePair.Create(p.Name, p.Value)));
        return new(new(Agent), new(new(names[0]), new(names[1])), values, Expected);
    }

    /// <summary>
    /// Restores the same flat JSON shape for editing.
    /// </summary>
    /// <param name="sample">
    /// The stored case.
    /// </param>
    public static CaseRequest From(PolicyCase sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        var values = sample.Arguments.ToDictionary(a => a.Name.Value,
            a => a.Kind == TypeCode.String
            ? JsonSerializer.SerializeToElement(a.Value) :
                JsonSerializer.Deserialize<JsonElement>(a.Value));
        return new(sample.Agent.Value, sample.Tool.Qualified,
            JsonSerializer.SerializeToElement(values), sample.Expected);
    }
}
