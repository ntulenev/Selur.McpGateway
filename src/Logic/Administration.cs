using System.Collections.Immutable;

using Selur.McpGateway.Abstractions.Application;
using Selur.McpGateway.Abstractions.Ports;
using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Logic;

/// <summary>
/// Edits the live directory and policy test suites.
/// </summary>
public sealed class Administration : IAdministration
{
    /// <summary>
    /// Sets up live policy editing and reusable access tests.
    /// </summary>
    /// <param name="registry">
    /// Stores assignments, tool grants, approval settings and test suites.
    /// </param>
    public Administration(
        IPolicyStore registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    /// <inheritdoc/>
    public DirectorySnapshot Read() => _registry.Read();

    /// <inheritdoc/>
    public void Assign(
        Assignment assignment,
        bool enabled) => _registry.Assign(assignment, enabled);

    /// <inheritdoc/>
    public void Allow(
        RoleId role,
        ToolId tool,
        ImmutableArray<ParameterRule> rules,
        DateTimeOffset? expires = null)
    {
        var definition = Read().Tools.SingleOrDefault(t => t.Id == tool)
            ?? throw new ConflictException("Unknown tool.");
        if (!definition.Supported)
        {
            throw new ConflictException("This tool has unsupported input constraints.");
        }
        _registry.Permit(new Grant(role, definition, rules) { Expires = expires });
    }

    /// <inheritdoc/>
    public void Deny(RoleId role, ToolId tool) => _registry.Deny(role, tool);

    /// <inheritdoc/>
    public void Review(
        ToolId tool,
        bool required,
        ImmutableArray<ParameterName> projection = default) =>
        _registry.Review(tool, required, projection);

    /// <inheritdoc/>
    public ImmutableArray<PolicySuite> Suites() => _registry.Suites();

    /// <inheritdoc/>
    public PolicySuite SaveSuite(PolicySuite suite) => _registry.SaveSuite(suite);

    private readonly IPolicyStore _registry;
}
