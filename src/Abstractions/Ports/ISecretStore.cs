using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Abstractions.Ports;

/// <summary>
/// Resolves protected service credentials.
/// </summary>
public interface ISecretStore
{
    /// <summary>
    /// Retrieves the credential for one destination.
    /// </summary>
    /// <param name="service">
    /// The registered service.
    /// </param>
    ServiceKey Get(Service service);
}
