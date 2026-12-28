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
        : this(role, tool, rules, fromStorage: false)
    {
    }

    /// <summary>
    /// Restores existing restrictions without turning impossible values into access.
    /// </summary>
    /// <param name="role">
    /// The role receiving access.
    /// </param>
    /// <param name="tool">
    /// The approved definition.
    /// </param>
    /// <param name="rules">
    /// The exact rules for this grant.
    /// </param>
    /// <param name="fromStorage">
    /// Whether the rules were previously persisted.
    /// </param>
    internal Grant(
        RoleId role,
        ToolDefinition tool,
        IEnumerable<ParameterRule> rules,
        bool fromStorage)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(rules);
        Role = role;
        Tool = tool;
        Rules = [.. rules];

        if (tool.MandatoryReview &&
            (!tool.Review || Rules.Length != 1 || Rules[0].Name.Value != "status" ||
            Rules[0].Values.IsDefaultOrEmpty))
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

        if (Rules.Any(rule => !rule.Values.IsEmpty))
        {
            if (!tool.Supported)
            {
                if (!fromStorage)
                    throw new ArgumentException("Unsupported tool schema.", nameof(tool));
                Incompatible = true;
                return;
            }
            using var schema = System.Text.Json.JsonDocument.Parse(tool.Schema);
            foreach (var rule in Rules.Where(rule => !rule.Values.IsEmpty))
            {
                bool Allowed(string value)
                {
                    return ScalarSchema.Allows(schema.RootElement,
                        new(rule.Name, value, TypeCode.String));
                }

                if (!fromStorage || tool.MandatoryReview)
                {
                    if (!rule.Values.All(Allowed))
                        throw new ArgumentException(
                            "Exact strings must match the field schema.", nameof(rules));
                }
                else if (tool.Required.Contains(rule.Name) && !rule.Values.Any(Allowed))
                {
                    Incompatible = true;
                }
            }
        }
    }

    /// <summary>
    /// Gets whether a stored restriction makes a required argument impossible.
    /// </summary>
    public bool Incompatible { get; }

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
        return !Incompatible && assignment.Role == Role &&
            Tool.Scoped != (assignment.Project == _global);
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
