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
            [.. state.Services.Select(s => new ServiceResponse(s.Id.Value, s.Endpoint.Address.AbsoluteUri)
            { Disabled = s.Disabled, Discovered = s.Discovered, ImportedFields = s.Binding?.Fields.ToArray() })],
            [.. state.Tools.Select(t => new ToolResponse(t.Id.Source.Value, t.Id.Name.Value, t.Description,
                [.. t.Parameters.Select(p => p.Value)], [.. t.Required.Select(p => p.Value)]) { MandatoryReview = t.MandatoryReview, Supported = t.Supported, Review = t.Review, Projection = [.. t.Projection.Select(f => f.Value)] })],
            [.. state.Assignments.Select(a => new AssignmentRequest(a.Agent.Value, a.Role.Value, a.Project.Value) { Expires = a.Expires })],
            [.. state.Grants.Select(g => new PolicyContract(g.Role.Value, g.Tool.Id.Source.Value, g.Tool.Id.Name.Value,
                [.. g.Rules.Select(r => new RuleContract(r.Name.Value, [.. r.Values]))]) { Expires = g.Expires })])
        { Revision = state.Revision, Budgets = [.. state.Budgets], Capacity = [.. state.Capacity], Suspended = [.. state.Suspended.Select(a => a.Value)] };
    }

    /// <summary>
    /// Maps a single audit row.
    /// </summary>
    /// <param name="entry">
    /// The completed attempt.
    /// </param>
    public static CallResponse Call(CallRecord entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new(entry.Timestamp, entry.Agent.Value, entry.Tool?.Qualified ?? "Unknown tool",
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
        return new(new(input.Agent), new(input.Role), new(input.Project)) { Expires = input.Expires };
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
        if (input.Any(r => r?.Values is null || r.Values.Any(string.IsNullOrEmpty)))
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
    public static ImmutableArray<Argument> Arguments(Dictionary<string, JsonElement> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return Mcp.ToolCodec.ParseFields(arguments);
    }
}
