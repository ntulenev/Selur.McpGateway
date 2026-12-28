using System.Collections.Immutable;
using System.Text.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Transport.Contracts;

/// <summary>
/// Maps the operator contract to validated inputs and credential-free views.
/// </summary>
public static class AdminMapper
{
    /// <summary>
    /// Projects an immutable registry snapshot.
    /// </summary>
    /// <param name="state">
    /// The current directory.
    /// </param>
    public static DirectoryResponse Directory(DirectorySnapshot state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new(
            [.. state.Agents.Select(a => a.Value)],
            [.. state.Services.Select(ServiceDetails)],
            [.. state.Tools.Select(ToolDetails)],
            [.. state.Assignments.Select(a =>
                new AssignmentRequest(a.Agent.Value, a.Role.Value, a.Project.Value)
                {
                    Expires = a.Expires
                })],
            [.. state.Grants.Select(GrantDetails)])
        {
            AsOf = state.AsOf,
            Revision = state.Revision,
            Budgets = [.. state.Budgets.Select(UsageResponse.From)],
            Capacity = [.. state.Capacity.Select(UsageResponse.From)],
            Suspended = [.. state.Suspended.Select(a => a.Value)]
        };
    }

    private static ServiceResponse ServiceDetails(Service service) =>
        new(service.Id.Value, service.Endpoint.Address.AbsoluteUri)
        {
            Disabled = service.Disabled,
            Discovered = service.Discovered,
            ImportedFields = service.Binding?.Fields.ToArray()
        };

    private static ToolResponse ToolDetails(ToolDefinition tool) =>
        new(tool.Id.Source.Value, tool.Id.Name.Value, tool.Description,
            [.. tool.Parameters.Select(p => p.Value)],
            [.. tool.Required.Select(p => p.Value)])
        {
            MandatoryReview = tool.MandatoryReview,
            Supported = tool.Supported,
            Constraints = Constraints(tool),
            Review = tool.Review,
            Projection = [.. tool.Projection.Select(f => f.Value)]
        };

    private static FieldConstraintResponse[] Constraints(ToolDefinition tool)
    {
        if (!tool.Supported || tool.Parameters.IsEmpty)
            return [];
        using var document = JsonDocument.Parse(tool.Schema);
        var properties = document.RootElement.GetProperty("properties");
        return [.. properties.EnumerateObject().Select(field =>
        {
            var rule = field.Value;
            return new FieldConstraintResponse(field.Name,
                rule.GetProperty("type").GetString()!,
                rule.TryGetProperty("enum", out var choices)
                    ? [.. choices.EnumerateArray()
                        .Where(item => item.ValueKind == JsonValueKind.String)
                        .Select(item => item.GetString()!)] : null,
                rule.TryGetProperty("minLength", out var min) ? min.GetInt32() : null,
                rule.TryGetProperty("maxLength", out var max) ? max.GetInt32() : null);
        })];
    }

    private static PolicyContract GrantDetails(Grant grant) =>
        new(grant.Role.Value, grant.Tool.Id.Source.Value, grant.Tool.Id.Name.Value,
            [.. grant.Rules.Select(r => new RuleContract(r.Name.Value, [.. r.Values]))])
        {
            Incompatible = grant.Incompatible,
            Expires = grant.Expires
        };

    /// <summary>
    /// Maps a single audit row.
    /// </summary>
    /// <param name="entry">
    /// The completed attempt.
    /// </param>
    public static CallResponse Call(CallRecord entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new(entry.Timestamp, entry.Agent.Value,
            entry.Tool?.Qualified ?? "Unknown tool",
            entry.Allowed, entry.Outcome, entry.Duration.TotalMilliseconds)
        { Sequence = entry.Sequence, Correlation = entry.Correlation };
    }

    /// <summary>
    /// Validates a submitted project assignment.
    /// </summary>
    /// <param name="input">
    /// The posted form.
    /// </param>
    public static Assignment Binding(AssignmentRequest input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new(new(input.Agent), new(input.Role),
            new(input.Project))
        { Expires = input.Expires };
    }

    /// <summary>
    /// Checks the shape of the argument allowlist.
    /// </summary>
    /// <param name="input">
    /// Field constraints from the operator.
    /// </param>
    public static ImmutableArray<ParameterRule> Rules(RuleContract[] input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Any(r => r?.Values is null))
        {
            throw new ArgumentException("Invalid field restrictions.", nameof(input));
        }

        return [.. input.Select(r => new ParameterRule(new(r.Name), [.. r.Values]))];
    }

    /// <summary>
    /// Parses a preview with the same scalar codec used by MCP.
    /// </summary>
    /// <param name="arguments">
    /// The input object.
    /// </param>
    public static ImmutableArray<Argument> Arguments(
        Dictionary<string, JsonElement> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return Mcp.ToolCodec.ParseFields(arguments);
    }
}
