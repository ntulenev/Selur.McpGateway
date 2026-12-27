namespace Selur.McpGateway.Models.Access;

/// <summary>
/// Indicates a sanitized downstream failure.
/// </summary>
public sealed class ServiceException : Exception
{
    /// <summary>
    /// Reports an unavailable service without propagating protocol details.
    /// </summary>
    public ServiceException() : base(
        "Service unavailable. Check the endpoint and credential.")
    {
    }
}
