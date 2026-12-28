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
    string[] Required)
{
    /// <summary>
    /// Indicates that the gateway understands every input constraint.
    /// </summary>
    public bool Supported { get; init; }

    /// <summary>
    /// Gets whether a reviewer must authorize dispatch.
    /// </summary>
    public bool Review { get; init; }

    /// <summary>
    /// Gets the approved structured result fields.
    /// </summary>
    public string[] Projection { get; init; } = [];

    /// <summary>
    /// Gets whether disabling human review is prohibited.
    /// </summary>
    public bool MandatoryReview { get; init; }

    /// <summary>
    /// Gets the input constraints used to edit exact grant values.
    /// </summary>
    public FieldConstraintResponse[] Constraints { get; init; } = [];
}
