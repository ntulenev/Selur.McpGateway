using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Describes an advertised tool and the fields known at discovery.
/// </summary>
/// <param name="Id">
/// The source-qualified identity.
/// </param>
/// <param name="Description">
/// The server description.
/// </param>
/// <param name="Schema">
/// The opaque MCP input schema.
/// </param>
/// <param name="Parameters">
/// The declared input fields.
/// </param>
/// <param name="Required">
/// The fields required for invocation.
/// </param>
public sealed record ToolDefinition(
    ToolId Id,
    string Description,
    string Schema,
    ImmutableArray<ParameterName> Parameters,
    ImmutableArray<ParameterName> Required)
{
    /// <summary>
    /// Gets whether the declared schema is fully supported.
    /// </summary>
    public bool Supported => ScalarSchema.Supports(Schema);

    /// <summary>
    /// Gets whether this tool accepts a project selector.
    /// </summary>
    public bool Scoped => Parameters.Contains(ProjectParameter);

    /// <summary>
    /// Identifies the argument reserved for project checks.
    /// </summary>
    public static ParameterName ProjectParameter { get; } = new("project");

    /// <summary>
    /// Gets whether each dispatch needs individual approval.
    /// </summary>
    public bool Review { get; init; }

    /// <summary>
    /// Gets the approved result fields, empty to trust free text.
    /// </summary>
    public ImmutableArray<ParameterName> Projection { get; init; } = [];

    /// <summary>
    /// Gets whether the binding mandates human review.
    /// </summary>
    public bool MandatoryReview { get; init; }
}
