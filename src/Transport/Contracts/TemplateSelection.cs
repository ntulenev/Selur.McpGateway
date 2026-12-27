namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Specifies a local grant selection.
/// </summary>
/// <param name="Role">
/// The local role.
/// </param>
/// <param name="Tools">
/// The selected qualified tool names.
/// </param>
public sealed record TemplateSelection(
    string Role,
    string[] Tools);
