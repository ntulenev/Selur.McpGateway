using Selur.McpGateway.Abstractions.Ports;

namespace Selur.McpGateway.Security;

/// <summary>
/// Reads the validated identity of the current HTTP request.
/// </summary>
/// <param name="accessor">
/// The request context source.
/// </param>
internal sealed class CurrentOperator(IHttpContextAccessor accessor) : ICurrentOperator
{
    /// <inheritdoc/>
    public string Name => accessor.HttpContext?.User.Identity?.Name ?? "@system";

    /// <inheritdoc/>
    public string? Registration => accessor.HttpContext?.User
        .FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
}
