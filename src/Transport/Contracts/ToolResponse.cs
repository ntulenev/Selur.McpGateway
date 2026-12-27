namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Describes a discovered tool for policy editing.
/// </summary>
/// <param name="Source">
/// The service prefix.
/// </param>
/// <param name="Tool">
/// The local name.
/// </param>
/// <param name="Description">
/// The advertised description.
/// </param>
/// <param name="Parameters">
/// Declared parameters.
/// </param>
/// <param name="Required">
/// Mandatory parameters.
/// </param>
public sealed record ToolResponse(
    string Source,
    string Tool,
    string Description,
    string[] Parameters,
    string[] Required);
