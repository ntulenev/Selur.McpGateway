using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Reads the active gateway directory.
/// </summary>
public interface IRegistry
{
    /// <summary>
    /// Reads the current registrations and policy.
    /// </summary>
    DirectorySnapshot Read();
}
