using System.Collections.Immutable;

namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Allows one role to invoke a tool with a closed set of input fields.
/// </summary>
public sealed class Grant
{
    /// <summary>
    /// Checks a proposed policy against the discovered input schema.
    /// </summary>
    /// <param name="role">
    /// The role receiving access.
    /// </param>
    /// <param name="tool">
    /// The approved tool definition.
    /// </param>
    /// <param name="rules">
    /// The allowed fields other than project.
    /// </param>
    public Grant(RoleId role, ToolDefinition tool, IEnumerable<ParameterRule> rules)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(rules);
        Role = role;
        Tool = tool;
        Rules = [.. rules];

        if (tool.MandatoryReview &&
            (!tool.Review || Rules.Length != 1 || Rules[0].Name.Value != "status" ||
            Rules[0].Values.IsDefaultOrEmpty || Rules[0].Values.Any(value =>
                !ScalarSchema.Allows(tool.Schema,
                    new(new("status"), value, TypeCode.String)))))
        {
            throw new ArgumentException("Choose explicit permitted target statuses.");
        }
        var fields = Rules.Select(r => r.Name).ToHashSet();
        if (fields.Count != Rules.Length ||
            fields.Contains(ToolDefinition.ProjectParameter) ||
            fields.Except(tool.Parameters).Any() ||
            tool.Required.Any(p => p != ToolDefinition.ProjectParameter &&
                !fields.Contains(p)))
        {
            throw new ArgumentException("Check the required and permitted fields.",
                nameof(rules));
        }
    }

    /// <summary>
    /// Gets the role that may use this grant.
    /// </summary>
    public RoleId Role { get; }

    /// <summary>
    /// Gets the approved tool.
    /// </summary>
    public ToolDefinition Tool { get; }

    /// <summary>
    /// Gets an immutable snapshot of the permitted parameters.
    /// </summary>
    public ImmutableArray<ParameterRule> Rules { get; }

    /// <summary>
    /// Tests access to the tool before disclosing its existence.
    /// </summary>
    /// <param name="assignment">
    /// The agent's project membership.
    /// </param>
    public bool VisibleTo(Assignment assignment)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        return assignment.Role == Role && Tool.Scoped != (assignment.Project == _global);
    }

    /// <summary>
    /// Checks all arguments against one complete grant and assignment.
    /// </summary>
    /// <param name="assignment">
    /// The role and project being evaluated.
    /// </param>
    /// <param name="arguments">
    /// The exact arguments that will be forwarded.
    /// </param>
    public bool Allows(Assignment assignment, ImmutableArray<Argument> arguments) =>
        VisibleTo(assignment) && Valid(arguments) &&
            MatchesProject(assignment, arguments) && MatchesValues(arguments);

    /// <summary>
    /// Checks the flat input against the tool schema.
    /// </summary>
    /// <param name="arguments">
    /// The proposed call.
    /// </param>
    internal bool Valid(ImmutableArray<Argument> arguments) =>
        !arguments.IsDefault && Tool.Supported &&
        arguments.All(a => ScalarSchema.Allows(Tool.Schema, a)) &&
        arguments.Select(a => a.Name).Distinct().Count() == arguments.Length &&
        Tool.Required.All(p => arguments.Any(a => a.Name == p)) &&
        (!Tool.Scoped || arguments.Any(a => a.Name == ToolDefinition.ProjectParameter &&
            a.Kind == TypeCode.String));

    /// <summary>
    /// Checks the project of a validated input.
    /// </summary>
    /// <param name="assignment">
    /// The candidate role binding.
    /// </param>
    /// <param name="arguments">
    /// The validated call.
    /// </param>
    internal bool MatchesProject(
        Assignment assignment,
        ImmutableArray<Argument> arguments) =>
        !Tool.Scoped || arguments.Any(a => a.Name == ToolDefinition.ProjectParameter &&
            a.Value == assignment.Project.Value);

    /// <summary>
    /// Tests the non-project fields together against this grant.
    /// </summary>
    /// <param name="arguments">
    /// The validated call.
    /// </param>
    internal bool MatchesValues(ImmutableArray<Argument> arguments) =>
        arguments.All(a => a.Name == ToolDefinition.ProjectParameter ||
            Rules.Any(r => r.Allows(a)));

    private static readonly ProjectId _global = new("global");

    /// <summary>
    /// Gets the exclusive deadline for the grant.
    /// </summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>
    /// Gets the durable identifier of this saved permission version.
    /// </summary>
    public PermissionVersion? Version { get; init; }

    /// <summary>
    /// Gets the original qualified tool name for a mapped template.
    /// </summary>
    public string? Origin { get; init; }
}
