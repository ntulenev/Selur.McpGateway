using System.Text.Json;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// A policy simulation with no service interaction.
/// </summary>
/// <param name="Agent">
/// The account name.
/// </param>
/// <param name="Tool">
/// The qualified tool name.
/// </param>
/// <param name="Arguments">
/// The candidate input fields.
/// </param>
public sealed record PreviewRequest(
    string Agent,
    string Tool,
    Dictionary<string, JsonElement> Arguments)
{

    /// <summary>
    /// Reads the preview before repeated fields can be collapsed.
    /// </summary>
    /// <param name="input">
    /// The original live or draft sample.
    /// </param>
    public static PreviewRequest Read(JsonElement input) =>
        PolicyJsonReader.Read<PreviewRequest>(input);
}
