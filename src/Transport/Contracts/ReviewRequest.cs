using System.Text.Json.Serialization;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// A tool review requirement.
/// </summary>
/// <param name="Source">
/// The service.
/// </param>
/// <param name="Tool">
/// The tool name.
/// </param>
/// <param name="Review">
/// Whether approval is mandatory.
/// </param>
public sealed record ReviewRequest(
    string Source,
    string Tool,
    [property: JsonRequired] bool Review)
{
    /// <summary>
    /// Gets the permitted structured fields, empty to allow text.
    /// </summary>
    public string[]? Projection { get; init; }

    /// <summary>
    /// Gets the optional precondition for direct policy changes.
    /// </summary>
    [JsonIgnore(
        Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PolicyConditionRequest? Condition { get; init; }
}
