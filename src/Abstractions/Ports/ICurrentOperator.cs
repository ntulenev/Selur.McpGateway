namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Identifies the acting operator for a policy transaction.
/// </summary>
public interface ICurrentOperator
{
    /// <summary>
    /// Gets the authenticated operator name or a system identity.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the current registration for a named operator.
    /// </summary>
    string? Registration => null;
}
